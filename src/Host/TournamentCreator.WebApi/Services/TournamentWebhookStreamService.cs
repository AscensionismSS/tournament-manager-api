using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.AspNetCore.Mvc;
using Tournaments.Contracts.Tournaments;

namespace TournamentCreator.WebApi.Services;

/// <summary>
/// Gerenciador leve em memória para Server-Sent Events (SSE).
/// Funciona como um Webhook Push HTTP unidirecional (0 bytes de tráfego ocioso, sem overhead de WebSocket).
/// Suporta inscrições por torneio específico (para a página do torneio) ou globais (para o Sininho de notificações).
/// Aplica limites por usuário e global para prevenir exaustão de conexões (DoS).
/// </summary>
public class TournamentWebhookStreamService
{
    public const int DefaultMaxConnectionsPerUser = 5;
    public const int DefaultMaxGlobalConnections = 500;

    private static readonly Guid GlobalStreamKey = Guid.Empty;
    private static readonly System.Text.Json.JsonSerializerOptions SseJsonOptions = new(System.Text.Json.JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Guid, Channel<TournamentWebhookEventDto>>> _subscribers = new();
    private readonly ConcurrentDictionary<Guid, string?> _subscriptionUsers = new();
    private readonly Dictionary<string, int> _userConnectionCounts = new(StringComparer.Ordinal);
    private readonly object _limitLock = new();
    private readonly int _maxConnectionsPerUser;
    private readonly int _maxGlobalConnections;
    private int _activeGlobalConnections;

    public TournamentWebhookStreamService()
        : this(DefaultMaxConnectionsPerUser, DefaultMaxGlobalConnections)
    {
    }

    public TournamentWebhookStreamService(int maxConnectionsPerUser, int maxGlobalConnections)
    {
        if (maxConnectionsPerUser <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxConnectionsPerUser));
        if (maxGlobalConnections <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxGlobalConnections));

        _maxConnectionsPerUser = maxConnectionsPerUser;
        _maxGlobalConnections = maxGlobalConnections;
    }

    public int ActiveGlobalConnections
    {
        get
        {
            lock (_limitLock)
            {
                return _activeGlobalConnections;
            }
        }
    }

    public bool TrySubscribe(
        Guid? tournamentId,
        string? userKey,
        out Guid subscriptionId,
        out ChannelReader<TournamentWebhookEventDto>? reader,
        out string? rejectionReason)
    {
        var normalizedUser = string.IsNullOrWhiteSpace(userKey) ? null : userKey.Trim();

        lock (_limitLock)
        {
            if (_activeGlobalConnections >= _maxGlobalConnections)
            {
                subscriptionId = Guid.Empty;
                reader = null;
                rejectionReason = "O servidor atingiu o limite máximo de conexões SSE simultâneas. Tente novamente em instantes.";
                return false;
            }

            if (normalizedUser is not null &&
                _userConnectionCounts.TryGetValue(normalizedUser, out var currentUserCount) &&
                currentUserCount >= _maxConnectionsPerUser)
            {
                subscriptionId = Guid.Empty;
                reader = null;
                rejectionReason = $"Limite máximo de {_maxConnectionsPerUser} conexões de eventos em tempo real simultâneas por usuário atingido.";
                return false;
            }

            _activeGlobalConnections++;
            if (normalizedUser is not null)
            {
                _userConnectionCounts[normalizedUser] = _userConnectionCounts.GetValueOrDefault(normalizedUser) + 1;
            }
        }

        var key = tournamentId ?? GlobalStreamKey;
        var subId = Guid.NewGuid();
        var channel = Channel.CreateBounded<TournamentWebhookEventDto>(new BoundedChannelOptions(16)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        var group = _subscribers.GetOrAdd(key, _ => new ConcurrentDictionary<Guid, Channel<TournamentWebhookEventDto>>());
        group[subId] = channel;
        _subscriptionUsers[subId] = normalizedUser;

        subscriptionId = subId;
        reader = channel.Reader;
        rejectionReason = null;
        return true;
    }

    public (Guid SubscriptionId, ChannelReader<TournamentWebhookEventDto> Reader) Subscribe(Guid? tournamentId = null, string? userKey = null)
    {
        if (!TrySubscribe(tournamentId, userKey, out var subId, out var reader, out var rejectionReason))
        {
            throw new InvalidOperationException(rejectionReason ?? "Limite de conexões SSE excedido.");
        }

        return (subId, reader!);
    }

    public void Unsubscribe(Guid? tournamentId, Guid subscriptionId)
    {
        var key = tournamentId ?? GlobalStreamKey;
        if (_subscribers.TryGetValue(key, out var group))
        {
            if (group.TryRemove(subscriptionId, out var channel))
            {
                channel.Writer.TryComplete();
            }

            if (key != GlobalStreamKey && group.IsEmpty)
            {
                _subscribers.TryRemove(KeyValuePair.Create(key, group));
            }
        }

        if (_subscriptionUsers.TryRemove(subscriptionId, out var userKey))
        {
            lock (_limitLock)
            {
                if (_activeGlobalConnections > 0)
                {
                    _activeGlobalConnections--;
                }

                if (userKey is not null && _userConnectionCounts.TryGetValue(userKey, out var count))
                {
                    if (count <= 1)
                    {
                        _userConnectionCounts.Remove(userKey);
                    }
                    else
                    {
                        _userConnectionCounts[userKey] = count - 1;
                    }
                }
            }
        }
    }

    public void Publish(TournamentWebhookEventDto evt)
    {
        // 1. Notifica quem está na página específica deste torneio
        if (_subscribers.TryGetValue(evt.TournamentId, out var tournamentGroup))
        {
            foreach (var kvp in tournamentGroup)
            {
                kvp.Value.Writer.TryWrite(evt);
            }
        }

        // 2. Notifica quem está escutando o Sininho Global em qualquer página do sistema
        if (_subscribers.TryGetValue(GlobalStreamKey, out var globalGroup))
        {
            foreach (var kvp in globalGroup)
            {
                kvp.Value.Writer.TryWrite(evt);
            }
        }
    }

    public async Task StreamToResponseAsync(HttpResponse response, Guid? tournamentId, CancellationToken ct, string? userKey = null)
    {
        if (!TrySubscribe(tournamentId, userKey, out var subId, out var reader, out var rejectionReason))
        {
            response.StatusCode = StatusCodes.Status429TooManyRequests;
            response.ContentType = "application/problem+json";

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Limite de Conexões SSE Excedido",
                Type = "https://tournaments.local/errors/sse-connection-limit",
                Detail = rejectionReason,
                Instance = response.HttpContext?.Request.Path
            };

            await response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken: ct);
            return;
        }

        response.Headers.Append("Content-Type", "text/event-stream");
        response.Headers.Append("Cache-Control", "no-cache");
        response.Headers.Append("Connection", "keep-alive");
        response.Headers.Append("X-Accel-Buffering", "no");

        try
        {
            await response.Body.FlushAsync(ct);

            await foreach (var evt in reader!.ReadAllAsync(ct))
            {
                var json = System.Text.Json.JsonSerializer.Serialize(evt, SseJsonOptions);
                await response.WriteAsync($"data: {json}\n\n", ct);
                await response.Body.FlushAsync(ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Cliente fechou a aba/desconectou normalmente
        }
        finally
        {
            Unsubscribe(tournamentId, subId);
        }
    }
}
