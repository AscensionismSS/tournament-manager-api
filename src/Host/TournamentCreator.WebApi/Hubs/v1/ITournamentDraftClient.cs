using Identity.Contracts.Auth;
using Tournaments.Contracts.Draft;
using Tournaments.Contracts.Security;

namespace TournamentCreator.WebApi.Hubs.v1;

/// <summary>
/// Contrato fortemente tipado dos métodos disparados pelo servidor para os clientes SignalR.
/// </summary>
public interface ITournamentDraftClient
{
    Task ReceiveDraftStateSnapshot(DraftStateSnapshotDto snapshot);
    Task ReceiveSubstitutionStarted(SubstitutionStartedEventDto evt);
    Task ReceiveSubstitutionCanceled(SubstitutionCanceledEventDto evt);
    Task ReceiveDraftCompleted(DraftCompletedEventDto evt);
    Task ReceiveSecuritySettingsChanged(PublicSecurityStatusDto settings);
    Task ReceiveSteamUnlocked(SteamUnlockedEventDto evt);
}
