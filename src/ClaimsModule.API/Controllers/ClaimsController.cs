using ClaimsModule.Application.Common.Models;
using ClaimsModule.Application.Features.Claims;
using ClaimsModule.Application.Features.Documents;
using ClaimsModule.Application.Features.Reserves;
using ClaimsModule.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClaimsModule.API.Controllers;

/// <summary>Claims: FNOL, list, detail, status workflow, parties, validation (spec 10.1).</summary>
[ApiController]
[Authorize]
[Route("api/claims")]
[Produces("application/json")]
public sealed class ClaimsController(ISender mediator) : ControllerBase
{
    /// <summary>FNOL: create a claim with loss event, parties, risk objects and an optional initial reserve.</summary>
    [HttpPost]
    [ProducesResponseType<ClaimCreatedDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ClaimCreatedDto>> Create(CreateClaimCommand command, CancellationToken ct)
    {
        var created = await mediator.Send(command, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>Paged list with filters. Repeat <c>status</c> for several statuses.</summary>
    [HttpGet]
    public Task<PagedResult<ClaimListItemDto>> List([FromQuery] ListClaimsQuery query, CancellationToken ct) =>
        mediator.Send(query, ct);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ClaimDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ClaimDetailDto> Get(Guid id, CancellationToken ct) => mediator.Send(new GetClaimQuery(id), ct);

    /// <summary>Move the claim through the state machine. 422 lists the blocking conditions.</summary>
    [HttpPut("{id:guid}/status")]
    [ProducesResponseType<ClaimStatusChangedDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ClaimStatusChangedDto> ChangeStatus(Guid id, ChangeStatusRequest request, CancellationToken ct) =>
        mediator.Send(new ChangeClaimStatusCommand(id, request.TargetStatus, request.Reason, request.ConfirmOpenReserves), ct);

    [HttpGet("{id:guid}/audit")]
    public Task<PagedResult<AuditEntryDto>> Audit(Guid id, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        mediator.Send(new GetClaimAuditLogQuery(id, page, pageSize), ct);

    [HttpPost("{id:guid}/parties")]
    [ProducesResponseType<ClaimPartyDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ClaimPartyDto>> AddParty(Guid id, PartyInput party, CancellationToken ct)
    {
        var created = await mediator.Send(new AddClaimPartyCommand(id, party), ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>Soft-removes the party (IsActive = false). 422 for the last Claimant.</summary>
    [HttpDelete("{id:guid}/parties/{partyId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveParty(Guid id, Guid partyId, CancellationToken ct)
    {
        await mediator.Send(new RemoveClaimPartyCommand(id, partyId), ct);
        return NoContent();
    }

    /// <summary>Re-run the claim rules and return the current validation issues.</summary>
    [HttpPost("{id:guid}/validate")]
    public Task<IReadOnlyList<ValidationIssueDto>> Validate(Guid id, CancellationToken ct) =>
        mediator.Send(new ValidateClaimCommand(id), ct);

    [HttpPost("{id:guid}/validation-issues/{issueId:guid}/acknowledge")]
    public Task<ValidationIssueDto> AcknowledgeIssue(Guid id, Guid issueId, AcknowledgeRequest request, CancellationToken ct) =>
        mediator.Send(new AcknowledgeValidationIssueCommand(id, issueId, request.Note), ct);

    /// <summary>Link a policy to a claim that was registered without one (unblocks reserves).</summary>
    [HttpPut("{id:guid}/policy")]
    public Task<IReadOnlyList<ValidationIssueDto>> LinkPolicy(Guid id, LinkPolicyRequest request, CancellationToken ct) =>
        mediator.Send(new LinkClaimPolicyCommand(id, request.PolicyId), ct);

    [HttpPut("{id:guid}/notes")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UpdateNotes(Guid id, UpdateNotesRequest request, CancellationToken ct)
    {
        await mediator.Send(new UpdateClaimNotesCommand(id, request.Notes), ct);
        return NoContent();
    }

    /// <summary>Manager only: allow approved reserves above $10,000,000 on this claim (BR-R-05).</summary>
    [HttpPost("{id:guid}/reserve-limit-override")]
    [Authorize(Roles = nameof(UserRole.Manager))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetReserveLimitOverride(Guid id, CancellationToken ct)
    {
        await mediator.Send(new SetReserveLimitOverrideCommand(id), ct);
        return NoContent();
    }

    // ------------------------------------------------------------------ documents (spec 10.1, 13)

    /// <summary>Upload a supporting document (multipart). PDF, JPEG, PNG, DOCX, XLSX, TXT or CSV, up to 50 MB.</summary>
    [HttpPost("{id:guid}/documents")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(DocumentRules.MaxFileSizeBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = DocumentRules.MaxFileSizeBytes + 1024 * 1024)]
    [ProducesResponseType<ClaimDocumentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ClaimDocumentDto>> UploadDocument(Guid id, [FromForm] UploadDocumentForm form, CancellationToken ct)
    {
        await using var content = form.File.OpenReadStream();
        var document = await mediator.Send(new UploadClaimDocumentCommand(
            id, form.File.FileName, form.File.ContentType, form.File.Length, content, form.DocumentType, form.Notes), ct);
        return StatusCode(StatusCodes.Status201Created, document);
    }

    /// <summary>Documents with a read-only download link valid for one hour.</summary>
    [HttpGet("{id:guid}/documents")]
    public Task<IReadOnlyList<ClaimDocumentDto>> Documents(Guid id, CancellationToken ct) =>
        mediator.Send(new ListClaimDocumentsQuery(id), ct);

    // ------------------------------------------------------------------ reserves (spec 10.2)

    /// <summary>Open or change a reserve component. 201 with the transaction and its approval status.</summary>
    [HttpPost("{id:guid}/reserves")]
    [ProducesResponseType<ReserveSubmissionDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ReserveSubmissionDto>> SubmitReserve(Guid id, SubmitReserveRequest request, CancellationToken ct)
    {
        var result = await mediator.Send(
            new SubmitReserveCommand(id, request.Component, request.Amount, request.ChangeReason, request.TransactionType), ct);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>Set a component to a new amount (assessment 3.3.3). Recorded as an Adjust for the difference.</summary>
    [HttpPut("{id:guid}/reserves/{reserveId:guid}")]
    [ProducesResponseType<ReserveSubmissionDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ReserveSubmissionDto>> UpdateReserve(Guid id, Guid reserveId, UpdateReserveRequest request, CancellationToken ct)
    {
        var result = await mediator.Send(new UpdateReserveAmountCommand(id, reserveId, request.NewAmount, request.ChangeReason), ct);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpGet("{id:guid}/reserves")]
    public Task<ClaimReservesDto> Reserves(Guid id, CancellationToken ct) => mediator.Send(new GetClaimReservesQuery(id), ct);

    /// <summary>Supervisor or Manager within authority; never the submitter.</summary>
    [HttpPost("{id:guid}/reserves/{txnId:guid}/approve")]
    [Authorize(Roles = $"{nameof(UserRole.Supervisor)},{nameof(UserRole.Manager)}")]
    public Task<ReserveTransactionDto> Approve(Guid id, Guid txnId, CancellationToken ct) =>
        mediator.Send(new ApproveReserveCommand(id, txnId), ct);

    [HttpPost("{id:guid}/reserves/{txnId:guid}/reject")]
    [Authorize(Roles = $"{nameof(UserRole.Supervisor)},{nameof(UserRole.Manager)}")]
    public Task<ReserveTransactionDto> Reject(Guid id, Guid txnId, RejectReserveRequest request, CancellationToken ct) =>
        mediator.Send(new RejectReserveCommand(id, txnId, request.RejectionReason), ct);

    /// <summary>The submitter withdraws a pending transaction (status Cancelled).</summary>
    [HttpPost("{id:guid}/reserves/{txnId:guid}/retract")]
    public Task<ReserveTransactionDto> Retract(Guid id, Guid txnId, CancellationToken ct) =>
        mediator.Send(new RetractReserveCommand(id, txnId), ct);

    /// <summary>Queue a failed GL posting again.</summary>
    [HttpPost("{id:guid}/reserves/{txnId:guid}/retry-posting")]
    public Task<ReserveTransactionDto> RetryPosting(Guid id, Guid txnId, CancellationToken ct) =>
        mediator.Send(new RetryReservePostingCommand(id, txnId), ct);
}

public sealed record ChangeStatusRequest(ClaimStatus TargetStatus, string? Reason, bool ConfirmOpenReserves = false);

public sealed record AcknowledgeRequest(string Note);

public sealed record LinkPolicyRequest(Guid PolicyId);

public sealed record UpdateNotesRequest(string? Notes);

public sealed record SubmitReserveRequest(
    ReserveComponentType Component,
    decimal? Amount,
    string ChangeReason,
    ReserveTransactionType TransactionType = ReserveTransactionType.Add);

public sealed record RejectReserveRequest(string RejectionReason);

public sealed record UpdateReserveRequest(decimal NewAmount, string ChangeReason);

public sealed class UploadDocumentForm
{
    public IFormFile File { get; init; } = null!;
    public DocumentType DocumentType { get; init; } = DocumentType.Other;
    public string? Notes { get; init; }
}
