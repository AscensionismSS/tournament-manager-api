using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Members;
using Identity.Domain.Entities;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Members.GetAdminMembers;

public class GetAdminMembersHandler : IRequestHandler<GetAdminMembersQuery, Result<IReadOnlyList<AdminMemberDto>>>
{
    private readonly IUserRepository _userRepository;
    private readonly IRootOwnerService? _rootOwnerService;

    public GetAdminMembersHandler(
        IUserRepository userRepository,
        IRootOwnerService? rootOwnerService = null)
    {
        _userRepository = userRepository;
        _rootOwnerService = rootOwnerService;
    }

    public async Task<Result<IReadOnlyList<AdminMemberDto>>> Handle(
        GetAdminMembersQuery request,
        CancellationToken cancellationToken)
    {
        var users = await _userRepository.GetAllAsync(cancellationToken);

        IEnumerable<User> query = users;

        if (request.HasSteam.HasValue)
        {
            query = request.HasSteam.Value
                ? query.Where(u => u.SteamId.HasValue && u.SteamId.Value > 0)
                : query.Where(u => !u.SteamId.HasValue || u.SteamId.Value == 0);
        }

        if (request.IsActive.HasValue)
        {
            query = query.Where(u => u.IsActive == request.IsActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLowerInvariant();
            query = query.Where(u =>
                u.DisplayName.ToLowerInvariant().Contains(search) ||
                (u.DotaPersonaName != null && u.DotaPersonaName.ToLowerInvariant().Contains(search)) ||
                (u.SteamId.HasValue && u.SteamId.Value.ToString().Contains(search))
            );
        }

        if (!string.IsNullOrWhiteSpace(request.Role))
        {
            var roleFilter = request.Role.Trim();
            query = query.Where(u =>
                u.Roles.Any(r => r.ToString().Equals(roleFilter, StringComparison.OrdinalIgnoreCase)) ||
                (u.PreferredRole.HasValue && u.PreferredRole.Value.ToString().Equals(roleFilter, StringComparison.OrdinalIgnoreCase))
            );
        }

        var ordered = query
            .OrderByDescending(u => u.DotaRankTier ?? 0)
            .ThenBy(u => u.DisplayName)
            .Select(u => u.ToAdminMemberDto(
                isRootOwner: _rootOwnerService?.IsRootOwner(u) == true,
                maskEmail: true))
            .ToList();

        return Result.Success<IReadOnlyList<AdminMemberDto>>(ordered);
    }
}
