using BuildingBlocks.Domain;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Services;

namespace Tournaments.Domain.Entities;

public partial class DraftSession
{
    public void AdvanceToSubstitutes(int expectedVersion)
    {
        ValidateVersion(expectedVersion);

        int totalStarterPicks = SnakeDraftTurnCalculator.GetTotalStarterPicks(TargetTeamCount);
        if (CurrentPickIndex < totalStarterPicks)
            throw new DomainException($"Todos os {totalStarterPicks} picks de titulares precisam ser concluídos antes de avançar para a fase de reservas.");

        if (State != DraftState.DraftingStarters)
            throw new DomainException("O draft não está na fase de escolha de titulares.");

        State = DraftState.DraftingSubstitutes;
        DraftVersion++;
    }

    public void StartSubstitution(Guid playerId, Guid teamId, int expectedVersion)
    {
        if (State != DraftState.Completed)
        {
            ValidateVersion(expectedVersion);
        }

        if (State != DraftState.DraftingStarters && State != DraftState.DraftingSubstitutes && State != DraftState.Completed)
            throw new DomainException("Substituição só pode ser acionada durante o Snake Draft ou com o torneio em andamento.");

        var team = _teams.FirstOrDefault(t => t.Id == teamId)
            ?? throw new DomainException("Equipe não encontrada.");

        if (!team.Starters.Any(p => p.Id == playerId))
            throw new DomainException("O jogador não pertence aos titulares desta equipe.");

        PreviousState = State;
        State = DraftState.Substituting;

        SubstitutingPlayerId = playerId;
        SubstitutingTeamId = teamId;
        DraftVersion++;
    }

    public void ConfirmSubstitution(Guid newPlayerId, int expectedVersion)
    {
        if (PreviousState != DraftState.Completed)
        {
            ValidateVersion(expectedVersion);
        }

        if (State != DraftState.Substituting || !SubstitutingPlayerId.HasValue || !SubstitutingTeamId.HasValue)
            throw new DomainException("Nenhuma substituição ativa no momento.");

        var newPlayer = _playerPool.FirstOrDefault(p => p.Id == newPlayerId)
            ?? throw new DomainException("Novo jogador não disponível na pool.");

        var team = _teams.First(t => t.Id == SubstitutingTeamId.Value);
        var oldPlayer = team.Starters.First(p => p.Id == SubstitutingPlayerId.Value);

        _playerPool.Remove(newPlayer);
        team.ReplaceStarter(oldPlayer.Id, newPlayer);
        _playerPool.Add(oldPlayer);

        State = PreviousState ?? DraftState.DraftingStarters;
        PreviousState = null;
        SubstitutingPlayerId = null;
        SubstitutingTeamId = null;
        DraftVersion++;
    }

    public void CancelSubstitution(int expectedVersion)
    {
        if (PreviousState != DraftState.Completed)
        {
            ValidateVersion(expectedVersion);
        }

        if (State != DraftState.Substituting)
            throw new DomainException("Nenhuma substituição em andamento para cancelar.");

        State = PreviousState ?? DraftState.DraftingStarters;
        PreviousState = null;
        SubstitutingPlayerId = null;
        SubstitutingTeamId = null;
        DraftVersion++;
    }

    public void AllocateReserve(Guid teamId, Guid playerId, int expectedVersion)
    {
        if (State != DraftState.Completed)
        {
            ValidateVersion(expectedVersion);
        }

        if (!SnakeDraftTurnCalculator.IsStarterPhaseComplete(CurrentPickIndex, TargetTeamCount))
            throw new DomainException("Fase de reservas ainda não está aberta. Todos os titulares devem ser escolhidos antes.");

        if (State == DraftState.DraftingStarters)
        {
            State = DraftState.DraftingSubstitutes;
        }
        else if (State != DraftState.DraftingSubstitutes && State != DraftState.Completed)
        {
            throw new DomainException("Fase de reservas não está disponível neste status.");
        }

        var team = _teams.FirstOrDefault(t => t.Id == teamId)
            ?? throw new DomainException("Equipe não encontrada.");

        var player = _playerPool.FirstOrDefault(p => p.Id == playerId)
            ?? throw new DomainException("Jogador não encontrado na pool.");

        _playerPool.Remove(player);
        team.AddReserve(player);
        DraftVersion++;
    }

    public void RemoveReserve(Guid teamId, Guid playerId, int expectedVersion)
    {
        if (State != DraftState.Completed)
        {
            ValidateVersion(expectedVersion);
        }

        if (State != DraftState.DraftingSubstitutes && State != DraftState.Completed)
            throw new DomainException("Remoção de reservas só é permitida na fase de reservas ou com o draft concluído.");

        var team = _teams.FirstOrDefault(t => t.Id == teamId)
            ?? throw new DomainException("Equipe não encontrada.");

        var removedPlayer = team.RemoveReserve(playerId);
        _playerPool.Add(removedPlayer);
        DraftVersion++;
    }
}
