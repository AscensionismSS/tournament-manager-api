using BuildingBlocks.Domain;
using Tournaments.Domain.Enums;

namespace Tournaments.Domain.Entities;

public partial class MatchSeries
{
    public void RecordGameReplay(
        Guid winnerTeamId,
        long durationSeconds,
        int teamAKills,
        int teamBKills,
        long? dotaMatchId = null,
        IEnumerable<PlayerGameStats>? playerStats = null,
        Guid? firstPickTeamId = null,
        IEnumerable<int>? teamABanHeroIds = null,
        IEnumerable<int>? teamBBanHeroIds = null,
        int? gameNumber = null,
        int teamARoshanKills = 0,
        int teamBRoshanKills = 0,
        int teamAAegisStolen = 0,
        int teamBAegisStolen = 0)
    {
        ValidateCanRecordGame(winnerTeamId);

        if (gameNumber.HasValue)
        {
            if (gameNumber.Value <= 0)
                throw new DomainException("O número do jogo deve ser maior que zero.");

            if (gameNumber.Value > _games.Count + 1)
                throw new DomainException($"Não é possível registrar o Jogo #{gameNumber.Value} antes de registrar o Jogo #{gameNumber.Value - 1}.");

            if (gameNumber.Value != _games.Count + 1)
                throw new DomainException($"Jogo número {gameNumber.Value} não encontrado na série.");
        }

        int nextGameNumber = _games.Count + 1;
        var game = MatchGame.CreateReplay(
            Id,
            nextGameNumber,
            winnerTeamId,
            durationSeconds,
            teamAKills,
            teamBKills,
            dotaMatchId,
            playerStats,
            firstPickTeamId,
            teamABanHeroIds,
            teamBBanHeroIds,
            teamARoshanKills,
            teamBRoshanKills,
            teamAAegisStolen,
            teamBAegisStolen);
        _games.Add(game);

        RecalculateScoresAndStatus();
    }

    public void RecordGameManual(
        Guid winnerTeamId,
        long durationSeconds,
        int teamAKills,
        int teamBKills,
        Guid? firstPickTeamId = null,
        IEnumerable<int>? teamABanHeroIds = null,
        IEnumerable<int>? teamBBanHeroIds = null,
        long? dotaMatchId = null,
        int? gameNumber = null)
    {
        if (Status == MatchSeriesStatus.Pending || !TeamAId.HasValue || !TeamBId.HasValue)
            throw new DomainException("Ambas as equipes precisam estar definidas na série antes de registrar um resultado.");

        if (Status != MatchSeriesStatus.ReadyToPlay && Status != MatchSeriesStatus.InProgress)
            throw new DomainException("A série não está disponível para receber novos jogos.");

        if (winnerTeamId != TeamAId && winnerTeamId != TeamBId)
            throw new DomainException("O time vencedor do mapa deve ser uma das equipes da série.");

        if (firstPickTeamId.HasValue && firstPickTeamId.Value != Guid.Empty &&
            firstPickTeamId.Value != TeamAId && firstPickTeamId.Value != TeamBId)
        {
            throw new DomainException("O time do First Pick deve ser uma das equipes da série.");
        }

        if (gameNumber.HasValue)
        {
            if (gameNumber.Value <= 0)
                throw new DomainException("O número do jogo deve ser maior que zero.");

            if (gameNumber.Value > _games.Count + 1)
                throw new DomainException($"Não é possível registrar o Jogo #{gameNumber.Value} antes de registrar o Jogo #{gameNumber.Value - 1}.");

            if (gameNumber.Value != _games.Count + 1)
                throw new DomainException($"Jogo número {gameNumber.Value} não encontrado na série.");
        }

        int nextGameNumber = _games.Count + 1;
        var game = MatchGame.CreateManual(
            Id,
            nextGameNumber,
            winnerTeamId,
            durationSeconds,
            teamAKills,
            teamBKills,
            firstPickTeamId,
            teamABanHeroIds,
            teamBBanHeroIds,
            dotaMatchId);

        Status = MatchSeriesStatus.InProgress;
        _games.Add(game);
        RecalculateScoresAndStatus();
    }

    public void RecordWalkover(Guid winnerTeamId)
    {
        if (Status == MatchSeriesStatus.Pending || !TeamAId.HasValue || !TeamBId.HasValue)
            throw new DomainException("Não é possível registrar resultado em uma partida cujas equipes ainda não foram definidas pelos confrontos anteriores.");

        if (Status != MatchSeriesStatus.ReadyToPlay && Status != MatchSeriesStatus.InProgress)
            throw new DomainException("Não é possível aplicar W.O. em série que não está pronta para jogar.");

        if (winnerTeamId != TeamAId && winnerTeamId != TeamBId)
            throw new DomainException("O time vencedor do W.O. deve ser um dos participantes da série.");

        int winsNeeded = GetWinsNeeded();
        while ((winnerTeamId == TeamAId ? ScoreTeamA : ScoreTeamB) < winsNeeded)
        {
            int nextGameNumber = _games.Count + 1;
            _games.Add(MatchGame.CreateWalkover(Id, nextGameNumber, winnerTeamId));
            if (winnerTeamId == TeamAId) ScoreTeamA++; else ScoreTeamB++;
        }

        FinalizeSeries(winnerTeamId);
    }

    public void RollbackResult()
    {
        if (Status != MatchSeriesStatus.Completed && Status != MatchSeriesStatus.InProgress)
            throw new DomainException("Apenas séries concluídas ou em andamento podem ser revertidas (Rollback).");

        _games.Clear();
        ScoreTeamA = 0;
        ScoreTeamB = 0;
        WinnerTeamId = null;
        LoserTeamId = null;
        Status = MatchSeriesStatus.ReadyToPlay;
    }

    public void RemoveLastGame()
    {
        if (_games.Count == 0)
            throw new DomainException("A série não possui jogos para remover.");

        _games.RemoveAt(_games.Count - 1);

        RecalculateScoresAndStatus();
    }

    public void UpdateGameFromReplay(
        int gameNumber,
        Guid winnerTeamId,
        long durationSeconds,
        int teamAKills,
        int teamBKills,
        long? dotaMatchId,
        IEnumerable<PlayerGameStats>? playerStats,
        Guid? firstPickTeamId = null,
        IEnumerable<int>? teamABanHeroIds = null,
        IEnumerable<int>? teamBBanHeroIds = null,
        int teamARoshanKills = 0,
        int teamBRoshanKills = 0,
        int teamAAegisStolen = 0,
        int teamBAegisStolen = 0)
    {
        if (gameNumber <= 0)
            throw new DomainException("O número do jogo deve ser maior que zero.");

        if (Status == MatchSeriesStatus.Pending || !TeamAId.HasValue || !TeamBId.HasValue)
            throw new DomainException("Não é possível registrar resultado em uma partida cujas equipes ainda não foram definidas pelos confrontos anteriores.");

        if (winnerTeamId != TeamAId && winnerTeamId != TeamBId)
            throw new DomainException("O time vencedor do mapa deve ser uma das equipes da série.");

        var game = _games.FirstOrDefault(g => g.GameNumber == gameNumber);
        if (game == null)
        {
            if (gameNumber > _games.Count + 1)
                throw new DomainException($"Não é possível registrar o Jogo #{gameNumber} antes de registrar o Jogo #{gameNumber - 1}.");

            throw new DomainException($"Jogo número {gameNumber} não encontrado na série.");
        }

        EnsureCanUpdateGameWinner(gameNumber, winnerTeamId);

        game.UpdateFromReplay(
            winnerTeamId,
            durationSeconds,
            teamAKills,
            teamBKills,
            dotaMatchId,
            playerStats,
            firstPickTeamId,
            teamABanHeroIds,
            teamBBanHeroIds,
            teamARoshanKills,
            teamBRoshanKills,
            teamAAegisStolen,
            teamBAegisStolen);

        RecalculateScoresAndStatus();
    }

    public void UpdateGame(
        int gameNumber,
        Guid winnerTeamId,
        long durationSeconds,
        int teamAKills,
        int teamBKills,
        Guid? firstPickTeamId = null,
        IEnumerable<int>? teamABanHeroIds = null,
        IEnumerable<int>? teamBBanHeroIds = null,
        long? dotaMatchId = null)
    {
        if (gameNumber <= 0)
            throw new DomainException("O número do jogo deve ser maior que zero.");

        if (Status == MatchSeriesStatus.Pending || !TeamAId.HasValue || !TeamBId.HasValue)
            throw new DomainException("Ambas as equipes precisam estar definidas na série antes de registrar um resultado.");

        if (winnerTeamId != TeamAId && winnerTeamId != TeamBId)
            throw new DomainException("O time vencedor do mapa deve ser uma das equipes da série.");

        if (firstPickTeamId.HasValue && firstPickTeamId.Value != Guid.Empty &&
            firstPickTeamId.Value != TeamAId && firstPickTeamId.Value != TeamBId)
        {
            throw new DomainException("O time do First Pick deve ser uma das equipes da série.");
        }

        var game = _games.FirstOrDefault(g => g.GameNumber == gameNumber);
        if (game == null)
        {
            if (gameNumber > _games.Count + 1)
                throw new DomainException($"Não é possível registrar o Jogo #{gameNumber} antes de registrar o Jogo #{gameNumber - 1}.");

            throw new DomainException($"Jogo número {gameNumber} não encontrado na série.");
        }

        EnsureCanUpdateGameWinner(gameNumber, winnerTeamId);

        game.UpdateManual(
            winnerTeamId,
            durationSeconds,
            teamAKills,
            teamBKills,
            firstPickTeamId,
            teamABanHeroIds,
            teamBBanHeroIds,
            dotaMatchId);

        RecalculateScoresAndStatus();
    }

    public void UpdateGameManual(
        int gameNumber,
        Guid winnerTeamId,
        long durationSeconds,
        int teamAKills,
        int teamBKills,
        Guid? firstPickTeamId = null,
        IEnumerable<int>? teamABanHeroIds = null,
        IEnumerable<int>? teamBBanHeroIds = null,
        long? dotaMatchId = null)
        => UpdateGame(gameNumber, winnerTeamId, durationSeconds, teamAKills, teamBKills, firstPickTeamId, teamABanHeroIds, teamBBanHeroIds, dotaMatchId);

    public void UpdateGameWalkover(int gameNumber, Guid winnerTeamId)
    {
        if (gameNumber <= 0)
            throw new DomainException("O número do jogo deve ser maior que zero.");

        if (Status == MatchSeriesStatus.Pending || !TeamAId.HasValue || !TeamBId.HasValue)
            throw new DomainException("Não é possível registrar resultado em uma partida cujas equipes ainda não foram definidas pelos confrontos anteriores.");

        if (winnerTeamId != TeamAId && winnerTeamId != TeamBId)
            throw new DomainException("O time vencedor do W.O. deve ser uma das equipes da série.");

        var game = _games.FirstOrDefault(g => g.GameNumber == gameNumber);
        if (game != null)
        {
            EnsureCanUpdateGameWinner(gameNumber, winnerTeamId);
            game.UpdateWalkover(winnerTeamId);
        }
        else if (gameNumber == _games.Count + 1)
        {
            if (Status != MatchSeriesStatus.ReadyToPlay && Status != MatchSeriesStatus.InProgress)
                throw new DomainException("A série não está disponível para receber novos jogos.");

            _games.Add(MatchGame.CreateWalkover(Id, gameNumber, winnerTeamId));
        }
        else if (gameNumber > _games.Count + 1)
        {
            throw new DomainException($"Não é possível registrar o Jogo #{gameNumber} antes de registrar o Jogo #{gameNumber - 1}.");
        }
        else
        {
            throw new DomainException($"Jogo número {gameNumber} não encontrado na série.");
        }

        RecalculateScoresAndStatus();
    }

    public void EnsureCanUpdateGameWinner(int gameNumber, Guid winnerTeamId)
    {
        var game = _games.FirstOrDefault(g => g.GameNumber == gameNumber);
        if (game != null && gameNumber < _games.Count && winnerTeamId != game.WinnerTeamId)
        {
            throw new DomainException(
                "Não é possível alterar o vencedor de um mapa anterior enquanto houver mapas seguintes registrados. Desfaça os mapas seguintes ou reverta a série.");
        }
    }
}
