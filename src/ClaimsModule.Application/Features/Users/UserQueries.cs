using AutoMapper;
using AutoMapper.QueryableExtensions;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;
using MediatR;

namespace ClaimsModule.Application.Features.Users;

public sealed record UserDto(Guid Id, Guid OrganisationId, string UserName, string DisplayName, string? Email, UserRole Role);

/// <summary>Seeded staff for the mock sign-in and the role switcher (spec 11.4).</summary>
public sealed record ListUsersQuery : IRequest<IReadOnlyList<UserDto>>;

internal sealed class ListUsersHandler(IReadStore store, IMapper mapper) : IRequestHandler<ListUsersQuery, IReadOnlyList<UserDto>>
{
    public async Task<IReadOnlyList<UserDto>> Handle(ListUsersQuery request, CancellationToken ct) =>
        await store.ToListAsync(
            store.Query<User>().Where(u => u.IsActive).OrderBy(u => u.Role).ThenBy(u => u.DisplayName)
                .ProjectTo<UserDto>(mapper.ConfigurationProvider), ct);
}
