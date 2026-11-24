using AutoMapper;
using ClaimsModule.Application.Features.Claims;
using ClaimsModule.Application.Features.Reference;
using ClaimsModule.Application.Features.Reserves;
using ClaimsModule.Application.Features.Users;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Application.Common.Mappings;

/// <summary>
/// Entity to DTO maps. Written so they also translate to SQL: list and detail queries use
/// ProjectTo, so only the columns a screen needs are read.
/// </summary>
public sealed class ClaimsMappingProfile : Profile
{
    public ClaimsMappingProfile()
    {
        CreateMap<Claim, ClaimListItemDto>()
            .ForMember(d => d.LossDate, o => o.MapFrom(s => s.LossEvent.LossDate))
            .ForMember(d => d.CauseOfLossCode, o => o.MapFrom(s => s.LossEvent.CauseOfLossCode))
            .ForMember(d => d.CauseOfLossName, o => o.MapFrom(s => s.LossEvent.Cause.Name))
            .ForMember(d => d.AssignedHandlerName, o => o.MapFrom(s => s.AssignedHandler != null ? s.AssignedHandler.DisplayName : null))
            .ForMember(d => d.TotalReserves, o => o.MapFrom(s => s.ReserveComponents.Sum(c => c.CurrentAmount)));

        CreateMap<Claim, ClaimDetailDto>()
            .ForMember(d => d.PolicyEffectiveDate, o => o.MapFrom(s => s.Policy != null ? s.Policy.EffectiveDate : (DateOnly?)null))
            .ForMember(d => d.PolicyExpirationDate, o => o.MapFrom(s => s.Policy != null ? s.Policy.ExpirationDate : (DateOnly?)null))
            .ForMember(d => d.AssignedHandlerName, o => o.MapFrom(s => s.AssignedHandler != null ? s.AssignedHandler.DisplayName : null))
            .ForMember(d => d.Reserves, o => o.MapFrom(s => s.ReserveComponents))
            .ForMember(d => d.AllowedTransitions, o => o.Ignore())
            .ForMember(d => d.RecentAudit, o => o.Ignore());

        CreateMap<LossEvent, LossEventDto>()
            .ForMember(d => d.CauseOfLossName, o => o.MapFrom(s => s.Cause.Name))
            .ForMember(d => d.PerilCategory, o => o.MapFrom(s => s.Cause.PerilCategory));

        CreateMap<ClaimParty, ClaimPartyDto>();
        CreateMap<ClaimRiskObject, RiskObjectDto>();
        CreateMap<ClaimValidationIssue, ValidationIssueDto>();
        CreateMap<ClaimDocument, DocumentSummaryDto>();

        CreateMap<ClaimReserveComponent, ReserveComponentSummaryDto>()
            .ForMember(d => d.PendingAmount, o => o.MapFrom(s =>
                s.History.Where(h => h.ApprovalStatus == ReserveApprovalStatus.PendingApproval).Sum(h => h.Amount)));

        CreateMap<ReserveHistory, ReserveTransactionDto>()
            .ForMember(d => d.Component, o => o.MapFrom(s => s.ReserveComponent.Component))
            .ForMember(d => d.SubmittedByName, o => o.Ignore())
            .ForMember(d => d.ApprovedByName, o => o.Ignore())
            .ForMember(d => d.RejectedByName, o => o.Ignore());

        CreateMap<ClaimAuditLog, AuditEntryDto>()
            .ForMember(d => d.CreatedByName, o => o.Ignore());

        CreateMap<ClaimDocument, Features.Documents.ClaimDocumentDto>()
            .ForMember(d => d.UploadedByName, o => o.Ignore())
            .ForMember(d => d.DownloadUrl, o => o.Ignore())
            .ForMember(d => d.DownloadUrlExpiresAt, o => o.Ignore());

        CreateMap<Policy, PolicyDto>();
        CreateMap<CauseOfLossCode, CauseOfLossCodeDto>();
        CreateMap<User, UserDto>();
    }
}
