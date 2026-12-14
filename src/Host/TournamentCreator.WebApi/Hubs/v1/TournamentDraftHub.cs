using Identity.Application.Common.Interfaces;
using Identity.Domain.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using TournamentCreator.WebApi.Services;
using Tournaments.Domain.Repositories;

namespace TournamentCreator.WebApi.Hubs.v1;

[Authorize]
public class TournamentDraftHub : Hub<ITournamentDraftClient>
{
    private readonly ILogger<TournamentDraftHub> _logger;
    private readonly SignalRUserConnectionRegistry? _connectionRegistry;

    public TournamentDraftHub(
        ILogger<TournamentDraftHub> logger,
        SignalRUserConnectionRegistry? connectionRegistry = null)
    {
        _logger = logger;
        _connectionRegistry = connectionRegistry;
    }

    public override async Task OnConnectedAsync()
    {
        if (Context.User?.Identity?.IsAuthenticated == true)
        {
            var userIdClaim = Context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                              ?? Context.User.FindFirst("sub")?.Value;

            if (Guid.TryParse(userIdClaim, out var userId) && userId != Guid.Empty)
            {
                try
                {
                    await ResolveAuthenticatedUserAsync("Acesso negado: sessão inválida.");
                }
                catch (HubException ex)
                {
                    _logger.LogWarning("Conexão SignalR {ConnectionId} do usuário {UserId} rejeitada na entrada: {Reason}", Context.ConnectionId, userId, ex.Message);
                    Context.Abort();
                    return;
                }

                _connectionRegistry?.Register(userId, Context);
                await Groups.AddToGroupAsync(Context.ConnectionId, GetUserGroupName(userId));
                _logger.LogInformation("Cliente {ConnectionId} autenticado associado automaticamente ao grupo {Group}", Context.ConnectionId, GetUserGroupName(userId));
            }
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userIdClaim = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                          ?? Context.User?.FindFirst("sub")?.Value;

        if (Guid.TryParse(userIdClaim, out var userId) && userId != Guid.Empty)
        {
            _connectionRegistry?.Unregister(userId, Context.ConnectionId);
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task JoinTournamentDraft(Guid tournamentId)
    {
        await ValidateTournamentDraftAccessAsync(tournamentId);

        string groupName = GetGroupName(tournamentId);
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        _logger.LogInformation("Cliente {ConnectionId} conectou ao grupo de draft do torneio {TournamentId}", Context.ConnectionId, tournamentId);
    }

    private async Task ValidateTournamentDraftAccessAsync(Guid tournamentId)
    {
        if (tournamentId == Guid.Empty)
            throw new HubException("Identificador de torneio inválido.");

        var (authenticatedUserId, isAdmin, _) = await ResolveAuthenticatedUserAsync("Acesso negado: autenticação obrigatória.");
        if (isAdmin)
            return;

        var requestServices = Context.GetHttpContext()?.RequestServices;
        if (requestServices is null)
            throw new HubException("Contexto de serviços indisponível para validar acesso ao draft.");

        if (requestServices.GetService<IServiceScopeFactory>() is { } draftScopeFactory)
        {
            using var scope = draftScopeFactory.CreateScope();
            var scopedDraftRepo = scope.ServiceProvider.GetService<IDraftSessionRepository>();
            if (scopedDraftRepo is not null)
            {
                await EnsureDraftSpectatorAccessAsync(scopedDraftRepo, tournamentId);
                return;
            }
        }

        var draftRepo = requestServices.GetService<IDraftSessionRepository>();
        if (draftRepo is not null)
        {
            await EnsureDraftSpectatorAccessAsync(draftRepo, tournamentId);
        }
    }

    private async Task EnsureDraftSpectatorAccessAsync(
        IDraftSessionRepository draftRepo,
        Guid tournamentId)
    {
        var draft = await draftRepo.GetByTournamentIdAsync(tournamentId, Context.ConnectionAborted);
        if (draft is null)
            throw new HubException("Sessão de draft não encontrada para este torneio.");

        if (draft.State == Tournaments.Domain.Enums.DraftState.Completed)
            throw new HubException("Acesso negado: o draft já foi concluído e permanece acessível apenas para administradores.");
    }

    public async Task LeaveTournamentDraft(Guid tournamentId)
    {
        string groupName = GetGroupName(tournamentId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);
        _logger.LogInformation("Cliente {ConnectionId} desconectou do grupo de draft do torneio {TournamentId}", Context.ConnectionId, tournamentId);
    }

    public static string GetGroupName(Guid tournamentId) => $"tournament-draft-{tournamentId}";

    public async Task JoinUserChannel(Guid userId)
    {
        await ValidateUserChannelAccessAsync(userId, "Acesso negado: Você não tem permissão para assinar o canal pessoal de outro usuário.");

        string groupName = GetUserGroupName(userId);
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        _logger.LogInformation("Cliente {ConnectionId} conectado ao canal pessoal do usuário {UserId}", Context.ConnectionId, userId);
    }

    public async Task LeaveUserChannel(Guid userId)
    {
        await ValidateUserChannelAccessAsync(userId, "Acesso negado: Você não tem permissão para gerenciar o canal pessoal de outro usuário.");

        string groupName = GetUserGroupName(userId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);
        _logger.LogInformation("Cliente {ConnectionId} desconectado do canal pessoal do usuário {UserId}", Context.ConnectionId, userId);
    }

    private async Task ValidateUserChannelAccessAsync(Guid targetUserId, string accessDeniedMessage)
    {
        try
        {
            var (authenticatedUserId, _, isSuperAdmin) = await ResolveAuthenticatedUserAsync(accessDeniedMessage);
            if (authenticatedUserId != targetUserId && !isSuperAdmin)
            {
                _logger.LogWarning("Tentativa não autorizada de acessar canal pessoal. Conexão {ConnectionId}, Usuário Solicitado {TargetUserId}", Context.ConnectionId, targetUserId);
                throw new HubException(accessDeniedMessage);
            }
        }
        catch (HubException)
        {
            _logger.LogWarning("Tentativa não autorizada de acessar canal pessoal. Conexão {ConnectionId}, Usuário Solicitado {TargetUserId}", Context.ConnectionId, targetUserId);
            throw;
        }
    }

    private async Task<(Guid UserId, bool IsAdmin, bool IsSuperAdmin)> ResolveAuthenticatedUserAsync(string accessDeniedMessage)
    {
        if (Context.User?.Identity?.IsAuthenticated != true)
            throw new HubException(accessDeniedMessage);

        var callerUserId = Context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                           ?? Context.User.FindFirst("sub")?.Value;

        if (!Guid.TryParse(callerUserId, out var authenticatedUserId) || authenticatedUserId == Guid.Empty)
            throw new HubException(accessDeniedMessage);

        bool isSuperAdmin = Context.User.IsInRole("SuperAdmin");
        bool isAdmin = isSuperAdmin || Context.User.IsInRole("TournamentAdmin");
        var requestServices = Context.GetHttpContext()?.RequestServices;

        if (requestServices?.GetService<IUserAuthStateCache>() is { } authStateCache &&
            HasUserRepositoryRegistered(requestServices))
        {
            var jtiClaim = Context.User?.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Jti)?.Value
                        ?? Context.User?.FindFirst("jti")?.Value;
            if (!string.IsNullOrWhiteSpace(jtiClaim) && authStateCache.IsAccessTokenRevoked(jtiClaim))
            {
                Context.Abort();
                throw new HubException("Sua sessão foi encerrada. Faça login novamente.");
            }

            var snapshot = await authStateCache.GetOrLoadAsync(
                authenticatedUserId,
                async ct =>
                {
                    var scopeFactory = requestServices.GetService<IServiceScopeFactory>();
                    if (scopeFactory is not null)
                    {
                        using var scope = scopeFactory.CreateScope();
                        var scopedRepo = scope.ServiceProvider.GetRequiredService<IUserRepository>();
                        var scopedUser = await scopedRepo.GetByIdAsync(authenticatedUserId, ct);
                        return scopedUser is null
                            ? new UserAuthSnapshot(false, false, string.Empty)
                            : new UserAuthSnapshot(true, scopedUser.IsActive, scopedUser.Role.ToString(), PasswordChangedAtUtc: scopedUser.PasswordChangedAtUtc, TokensRevokedBeforeUtc: scopedUser.TokensRevokedBeforeUtc);
                    }

                    var repo = requestServices.GetRequiredService<IUserRepository>();
                    var user = await repo.GetByIdAsync(authenticatedUserId, ct);
                    return user is null
                        ? new UserAuthSnapshot(false, false, string.Empty)
                        : new UserAuthSnapshot(true, user.IsActive, user.Role.ToString(), PasswordChangedAtUtc: user.PasswordChangedAtUtc, TokensRevokedBeforeUtc: user.TokensRevokedBeforeUtc);
                },
                Context.ConnectionAborted);

            if (!snapshot.Exists || !snapshot.IsActive)
            {
                Context.Abort();
                throw new HubException("Sua conta está desativada.");
            }

            if (snapshot.PasswordChangedAtUtc.HasValue)
            {
                var pwdIatClaim = Context.User?.FindFirst("pwd_iat")?.Value;
                if (!long.TryParse(pwdIatClaim, out var issuedTicks) ||
                    issuedTicks < snapshot.PasswordChangedAtUtc.Value.Ticks)
                {
                    Context.Abort();
                    throw new HubException("Sua sessão foi encerrada após alteração de senha. Faça login novamente.");
                }
            }

            if (snapshot.TokensRevokedBeforeUtc.HasValue)
            {
                var pwdIatClaim = Context.User?.FindFirst("pwd_iat")?.Value;
                if (!long.TryParse(pwdIatClaim, out var issuedTicks) ||
                    issuedTicks < snapshot.TokensRevokedBeforeUtc.Value.Ticks)
                {
                    Context.Abort();
                    throw new HubException("Sua sessão foi encerrada. Faça login novamente.");
                }
            }

            if (!string.IsNullOrWhiteSpace(snapshot.Role))
            {
                isSuperAdmin = string.Equals(snapshot.Role, "SuperAdmin", StringComparison.OrdinalIgnoreCase);
                isAdmin = isSuperAdmin
                       || string.Equals(snapshot.Role, "TournamentAdmin", StringComparison.OrdinalIgnoreCase);
            }
        }

        return (authenticatedUserId, isAdmin, isSuperAdmin);
    }

    private static bool HasUserRepositoryRegistered(IServiceProvider requestServices)
    {
        if (requestServices.GetService<IServiceScopeFactory>() is { } scopeFactory)
        {
            using var scope = scopeFactory.CreateScope();
            return scope.ServiceProvider.GetService<IUserRepository>() is not null;
        }

        return requestServices.GetService<IUserRepository>() is not null;
    }

    public static string GetUserGroupName(Guid userId) => $"user-{userId}";
}
