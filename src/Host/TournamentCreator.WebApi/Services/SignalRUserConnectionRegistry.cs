using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace TournamentCreator.WebApi.Services;

/// <summary>
/// Rastreia conexões SignalR ativas por usuário para permitir desconexão imediata
/// quando a conta é desativada ou a senha é redefinida.
/// </summary>
public class SignalRUserConnectionRegistry
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, HubCallerContext>> _connectionsByUser = new();

    public void Register(Guid userId, HubCallerContext context)
    {
        if (userId == Guid.Empty || string.IsNullOrWhiteSpace(context.ConnectionId))
        {
            return;
        }

        var userConnections = _connectionsByUser.GetOrAdd(
            userId,
            _ => new ConcurrentDictionary<string, HubCallerContext>(StringComparer.Ordinal));

        userConnections[context.ConnectionId] = context;
    }

    public void Unregister(Guid userId, string connectionId)
    {
        if (userId == Guid.Empty || string.IsNullOrWhiteSpace(connectionId))
        {
            return;
        }

        if (_connectionsByUser.TryGetValue(userId, out var userConnections))
        {
            userConnections.TryRemove(connectionId, out _);
            if (userConnections.IsEmpty)
            {
                _connectionsByUser.TryRemove(KeyValuePair.Create(userId, userConnections));
            }
        }
    }

    public int AbortUserConnections(Guid userId)
    {
        if (userId == Guid.Empty || !_connectionsByUser.TryRemove(userId, out var userConnections))
        {
            return 0;
        }

        int aborted = 0;
        foreach (var kvp in userConnections)
        {
            try
            {
                kvp.Value.Abort();
                aborted++;
            }
            catch
            {
                // Conexão pode já ter sido encerrada concorrentemente
            }
        }

        return aborted;
    }
}
