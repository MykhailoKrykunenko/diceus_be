using System.Text;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using ClaimsModule.Application.Common;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Application.Common.Exceptions;
using ClaimsModule.Application.Features.Claims;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ClaimsModule.Application.Features.Documents;

public sealed record ClaimDocumentDto
{
    public Guid Id { get; init; }
    public DocumentType DocumentType { get; init; }
    public string DocumentName { get; init; } = null!;
    public string ContentType { get; init; } = null!;
    public long FileSizeBytes { get; init; }
    public DateTimeOffset UploadedAt { get; init; }
    public Guid? UploadedByUserId { get; init; }
    public string? UploadedByName { get; init; }
    public string? Notes { get; init; }
    public string BlobPath { get; init; } = null!;

    /// <summary>Read-only link valid for one hour (BR-D-02).</summary>
    public Uri? DownloadUrl { get; init; }
    public DateTimeOffset? DownloadUrlExpiresAt { get; init; }
}

/// <summary>Allowed uploads (spec 13): PDF, JPEG, PNG, DOCX, XLSX, TXT, CSV, each with its expected extensions.</summary>
public static class DocumentRules
{
    public const long MaxFileSizeBytes = 50L * 1024 * 1024;
    public const int MaxFileNameLength = 200;
    public static readonly TimeSpan DownloadUrlLifetime = TimeSpan.FromHours(1);

    public static readonly IReadOnlyDictionary<string, string[]> AllowedTypes = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["application/pdf"] = [".pdf"],
        ["image/jpeg"] = [".jpg", ".jpeg"],
        ["image/png"] = [".png"],
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"] = [".docx"],
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"] = [".xlsx"],
        ["text/plain"] = [".txt"],
        ["text/csv"] = [".csv"]
    };

    /// <summary>
    /// BR-D-01: keeps only the last path segment, drops traversal and control characters, and allows only
    /// letters, digits, space, dot, dash, underscore and brackets. Never returns an empty name.
    /// </summary>
    public static string SanitiseFileName(string? fileName)
    {
        var name = (fileName ?? "").Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..];

        var builder = new StringBuilder(name.Length);
        foreach (var ch in name.Normalize(NormalizationForm.FormC))
        {
            builder.Append(char.IsLetterOrDigit(ch) || ch is ' ' or '.' or '-' or '_' or '(' or ')' ? ch : '_');
        }

        var cleaned = builder.ToString().Trim();
        while (cleaned.Contains(".."))
        {
            cleaned = cleaned.Replace("..", ".");
        }

        cleaned = cleaned.TrimEnd('.', ' ');
        if (cleaned.Length == 0 || cleaned.StartsWith('.'))
        {
            cleaned = "document" + cleaned;
        }

        if (cleaned.Length > MaxFileNameLength)
        {
            var extension = Path.GetExtension(cleaned);
            cleaned = cleaned[..(MaxFileNameLength - extension.Length)] + extension;
        }

        return cleaned;
    }

    public static string BlobPath(Guid organisationId, Guid claimId, string fileName) => $"{organisationId}/{claimId}/{fileName}";
}

// ---------------------------------------------------------------- POST /api/claims/{id}/documents

public sealed record UploadClaimDocumentCommand(
    Guid ClaimId,
    string FileName,
    string ContentType,
    long Length,
    Stream Content,
    DocumentType DocumentType,
    string? Notes) : IRequest<ClaimDocumentDto>;

public sealed class UploadClaimDocumentValidator : AbstractValidator<UploadClaimDocumentCommand>
{
    public UploadClaimDocumentValidator()
    {
        RuleFor(c => c.Length)
            .GreaterThan(0).OverridePropertyName("File").WithMessage("The file is empty.")
            .LessThanOrEqualTo(DocumentRules.MaxFileSizeBytes).OverridePropertyName("File").WithMessage("The file is larger than 50 MB.");

        RuleFor(c => c.ContentType)
            .Must(type => DocumentRules.AllowedTypes.ContainsKey(type))
            .OverridePropertyName("File")
            .WithMessage("File type is not allowed. Allowed: PDF, JPEG, PNG, DOCX, XLSX, TXT, CSV.");

        RuleFor(c => c)
            .Must(c => DocumentRules.AllowedTypes.TryGetValue(c.ContentType, out var extensions)
                && extensions.Contains(Path.GetExtension(c.FileName), StringComparer.OrdinalIgnoreCase))
            .When(c => DocumentRules.AllowedTypes.ContainsKey(c.ContentType))
            .OverridePropertyName("File")
            .WithMessage("The file extension does not match its content type.");

        RuleFor(c => c.DocumentType).IsInEnum();
        RuleFor(c => c.Notes).MaximumLength(500);
    }
}

internal sealed class UploadClaimDocumentHandler(
    IClaimRepository claims,
    IReadStore store,
    IStorageService storage,
    IUnitOfWork unitOfWork,
    ICurrentUser user,
    TimeProvider clock,
    IMapper mapper,
    ILogger<UploadClaimDocumentHandler> logger) : IRequestHandler<UploadClaimDocumentCommand, ClaimDocumentDto>
{
    public async Task<ClaimDocumentDto> Handle(UploadClaimDocumentCommand command, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(command.ClaimId, ct);
        var fileName = await UniqueNameAsync(claim, DocumentRules.SanitiseFileName(command.FileName), ct);
        var path = DocumentRules.BlobPath(claim.OrganisationId, claim.Id, fileName);

        // Store the bytes first: a metadata row must never point at a missing file.
        await storage.SaveAsync(path, command.Content, command.ContentType, ct);

        try
        {
            var document = claim.AddDocument(command.DocumentType, fileName, path, command.ContentType, command.Length,
                user.RequireUserId(), command.Notes, clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(ct);
            return mapper.Map<ClaimDocumentDto>(document);
        }
        catch
        {
            // Compensate: the claim was not updated, so remove the orphaned file.
            try
            {
                await storage.DeleteAsync(path, CancellationToken.None);
            }
            catch (Exception cleanup)
            {
                logger.LogWarning(cleanup, "Could not remove orphaned document {Path}", path);
            }

            throw;
        }
    }

    /// <summary>Same name on the same claim gets " (2)", " (3)"... so uploads never overwrite each other.</summary>
    private async Task<string> UniqueNameAsync(Claim claim, string fileName, CancellationToken ct)
    {
        var taken = (await store.ToListAsync(
                store.Query<ClaimDocument>().Where(d => d.ClaimId == claim.Id).Select(d => d.DocumentName), ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        var candidate = fileName;
        for (var n = 2; taken.Contains(candidate) || await storage.ExistsAsync(DocumentRules.BlobPath(claim.OrganisationId, claim.Id, candidate), ct); n++)
        {
            candidate = $"{stem} ({n}){extension}";
        }

        return candidate;
    }
}

// ---------------------------------------------------------------- GET /api/claims/{id}/documents

public sealed record ListClaimDocumentsQuery(Guid ClaimId) : IRequest<IReadOnlyList<ClaimDocumentDto>>;

internal sealed class ListClaimDocumentsHandler(IReadStore store, IStorageService storage, TimeProvider clock, IMapper mapper)
    : IRequestHandler<ListClaimDocumentsQuery, IReadOnlyList<ClaimDocumentDto>>
{
    public async Task<IReadOnlyList<ClaimDocumentDto>> Handle(ListClaimDocumentsQuery request, CancellationToken ct)
    {
        if (!await store.AnyAsync(store.Query<Claim>().Where(c => c.Id == request.ClaimId), ct))
        {
            throw new NotFoundException(nameof(Claim), request.ClaimId);
        }

        var documents = await store.ToListAsync(
            store.Query<ClaimDocument>().Where(d => d.ClaimId == request.ClaimId).OrderByDescending(d => d.UploadedAt)
                .ProjectTo<ClaimDocumentDto>(mapper.ConfigurationProvider), ct);

        var names = await UserNames.LoadAsync(store, documents.Select(d => d.UploadedByUserId), ct);
        var expiresAt = clock.GetUtcNow() + DocumentRules.DownloadUrlLifetime;

        var result = new List<ClaimDocumentDto>(documents.Count);
        foreach (var document in documents)
        {
            result.Add(document with
            {
                UploadedByName = document.UploadedByUserId is { } id ? names.GetValueOrDefault(id) : null,
                DownloadUrl = await storage.GetReadUrlAsync(document.BlobPath, DocumentRules.DownloadUrlLifetime, ct),
                DownloadUrlExpiresAt = expiresAt
            });
        }

        return result;
    }
}
