using Identity.Contracts.Auth;

namespace Identity.Application.Common.Interfaces;

public interface IUserRealtimeNotifier
{
    Task NotifySteamUnlockedAsync(Guid userId, SteamUnlockedEventDto evt, CancellationToken ct = default);

    Task DisconnectUserAsync(Guid userId, CancellationToken ct = default) => Task.CompletedTask;
}
