using BuildingBlocks.Domain;
using Identity.Contracts.Members;
using Identity.Domain.Entities;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Members.GetPublicMembers;

public class GetPublicMembersHandler : IRequestHandler<GetPublicMembersQuery, Result<IReadOnlyList<PublicMemberDto>>>
{
    private readonly IUserRepository _userRepository;

    public GetPublicMembersHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    public async Task<Result<IReadOnlyList<PublicMemberDto>>> Handle(
        GetPublicMembersQuery request,
        CancellationToken cancellationToken)
    {
        var users = await _userRepository.GetAllAsync(cancellationToken);

        // Diretório público exibe exclusivamente contas ativas
        IEnumerable<User> query = users.Where(u => u.IsActive);

        if (request.HasSteam.HasValue)
        {
            query = request.HasSteam.Value
                ? query.Where(u => u.SteamId.HasValue && u.SteamId.Value > 0)
                : query.Where(u => !u.SteamId.HasValue || u.SteamId.Value == 0);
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
            .Select(u => u.ToPublicMemberDto())
            .ToList();

        return Result.Success<IReadOnlyList<PublicMemberDto>>(ordered);
    }
}
