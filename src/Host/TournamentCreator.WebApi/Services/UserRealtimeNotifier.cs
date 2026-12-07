using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Microsoft.AspNetCore.SignalR;
using TournamentCreator.WebApi.Hubs.v1;

namespace TournamentCreator.WebApi.Services;

public class UserRealtimeNotifier : IUserRealtimeNotifier
{
    private readonly IHubContext<TournamentDraftHub, ITournamentDraftClient> _hubContext;
    private readonly ILogger<UserRealtimeNotifier> _logger;
    private readonly SignalRUserConnectionRegistry? _connectionRegistry;

    public UserRealtimeNotifier(
        IHubContext<TournamentDraftHub, ITournamentDraftClient> hubContext,
        ILogger<UserRealtimeNotifier> logger,
        SignalRUserConnectionRegistry? connectionRegistry = null)
    {
        _hubContext = hubContext;
        _logger = logger;
        _connectionRegistry = connectionRegistry;
    }

    public async Task NotifySteamUnlockedAsync(Guid userId, SteamUnlockedEventDto evt, CancellationToken ct = default)
    {
        string group = TournamentDraftHub.GetUserGroupName(userId);
        _logger.LogInformation("Enviando notificação em tempo real de desbloqueio de Steam para usuário {UserId} no grupo {Group}", userId, group);
        await _hubContext.Clients.Group(group).ReceiveSteamUnlocked(evt);
    }

    public Task DisconnectUserAsync(Guid userId, CancellationToken ct = default)
    {
        var aborted = _connectionRegistry?.AbortUserConnections(userId) ?? 0;
        if (aborted > 0)
        {
            _logger.LogInformation("Encerradas {Count} conexões SignalR ativas para o usuário {UserId} após revogação de sessão.", aborted, userId);
        }

        return Task.CompletedTask;
    }
}
