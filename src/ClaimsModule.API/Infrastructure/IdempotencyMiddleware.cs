using System.Security.Cryptography;
using System.Text;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace ClaimsModule.API.Infrastructure;

/// <summary>
/// Spec 10: write operations are idempotent when the caller sends an Idempotency-Key header.
/// The first request stores an in-progress marker (unique per tenant + key), runs, and stores its
/// response. A repeat with the same body gets the stored response replayed; a repeat while the first
/// is still running gets 409; the same key with a different body gets 422. Server errors are not
/// stored, so the client can retry them with the same key.
/// </summary>
public sealed class IdempotencyMiddleware(RequestDelegate next)
{
    public const string Header = "Idempotency-Key";
    private const int MaxKeyLength = 200;
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    public async Task InvokeAsync(
        HttpContext context, IIdempotencyStore store, ICurrentTenant tenant, ICurrentUser user, TimeProvider clock)
    {
        var key = context.Request.Headers[Header].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(key) || !IsWrite(context.Request.Method) || !context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        if (key.Length > MaxKeyLength)
        {
            await WriteProblem(context, StatusCodes.Status400BadRequest, $"{Header} must be at most {MaxKeyLength} characters.");
            return;
        }

        var hash = await HashRequestAsync(context.Request);
        var existing = await store.FindAsync(key, context.RequestAborted);
        if (existing is not null)
        {
            await Replay(context, existing, hash);
            return;
        }

        var record = new IdempotencyRecord(tenant.OrganisationId, key, user.UserId, context.Request.Method,
            context.Request.Path.Value ?? "", hash, clock.GetUtcNow(), Retention);

        if (!await store.TryStartAsync(record, context.RequestAborted))
        {
            await WriteProblem(context, StatusCodes.Status409Conflict, "A request with this Idempotency-Key is already being processed.");
            return;
        }

        var originalBody = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await next(context);
        }
        finally
        {
            context.Response.Body = originalBody;
        }

        buffer.Position = 0;
        var body = await new StreamReader(buffer).ReadToEndAsync();
        if (context.Response.StatusCode >= 500)
        {
            await store.AbandonAsync(record, CancellationToken.None);
        }
        else
        {
            await store.CompleteAsync(record, context.Response.StatusCode, body, clock.GetUtcNow(), CancellationToken.None);
        }

        buffer.Position = 0;
        await buffer.CopyToAsync(originalBody);
    }

    private static async Task Replay(HttpContext context, IdempotencyRecord existing, string hash)
    {
        if (existing.RequestHash != hash)
        {
            await WriteProblem(context, StatusCodes.Status422UnprocessableEntity,
                $"This {Header} was already used for a different request.");
            return;
        }

        if (!existing.IsCompleted)
        {
            await WriteProblem(context, StatusCodes.Status409Conflict, "A request with this Idempotency-Key is already being processed.");
            return;
        }

        context.Response.StatusCode = existing.ResponseStatusCode!.Value;
        context.Response.Headers["Idempotent-Replayed"] = "true";
        if (!string.IsNullOrEmpty(existing.ResponseBody))
        {
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(existing.ResponseBody);
        }
    }

    private static async Task<string> HashRequestAsync(HttpRequest request)
    {
        request.EnableBuffering();
        using var sha = SHA256.Create();
        var prefix = Encoding.UTF8.GetBytes($"{request.Method} {request.Path}{request.QueryString}\n");
        sha.TransformBlock(prefix, 0, prefix.Length, null, 0);

        var chunk = new byte[8192];
        int read;
        while ((read = await request.Body.ReadAsync(chunk)) > 0)
        {
            sha.TransformBlock(chunk, 0, read, null, 0);
        }

        sha.TransformFinalBlock([], 0, 0);
        request.Body.Position = 0;
        return Convert.ToHexString(sha.Hash!);
    }

    private static bool IsWrite(string method) =>
        HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsDelete(method) || HttpMethods.IsPatch(method);

    private static Task WriteProblem(HttpContext context, int status, string title)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = title, Type = "IdempotencyError" },
            options: null, contentType: "application/problem+json");
    }
}
