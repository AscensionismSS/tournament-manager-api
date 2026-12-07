using BuildingBlocks.Domain;
using Tournaments.Domain.Enums;

namespace Tournaments.Domain.Entities;

public partial class MatchSeries : AggregateRoot<Guid>
{
    private readonly List<MatchGame> _games = [];

    public Guid TournamentId { get; private set; }
    public string SlotCode { get; private set; } = string.Empty;
    public int Round { get; private set; } = 1;
    public SeriesFormat Format { get; private set; }
    public MatchSeriesStatus Status { get; private set; }

    public Guid? TeamAId { get; private set; }
    public string? TeamAName { get; private set; }
    public int ScoreTeamA { get; private set; }

    public Guid? TeamBId { get; private set; }
    public string? TeamBName { get; private set; }
    public int ScoreTeamB { get; private set; }

    public Guid? WinnerTeamId { get; private set; }
    public Guid? LoserTeamId { get; private set; }

    public IReadOnlyCollection<MatchGame> Games => _games.AsReadOnly();

    protected MatchSeries() { }

    public MatchSeries(Guid tournamentId, string slotCode, SeriesFormat format, int round = 1)
    {
        Id = Guid.NewGuid();
        TournamentId = tournamentId;
        SlotCode = slotCode;
        Format = format;
        Round = round > 0 ? round : 1;
        Status = MatchSeriesStatus.Pending;
    }

    public void AssignTeams(Guid teamAId, string teamAName, Guid teamBId, string teamBName)
    {
        TeamAId = teamAId;
        TeamAName = teamAName;
        TeamBId = teamBId;
        TeamBName = teamBName;
        Status = MatchSeriesStatus.ReadyToPlay;
    }

    public void AssignTeamA(Guid teamId, string teamName)
    {
        TeamAId = teamId;
        TeamAName = teamName;
        CheckIfReady();
    }

    public void AssignTeamB(Guid teamId, string teamName)
    {
        TeamBId = teamId;
        TeamBName = teamName;
        CheckIfReady();
    }

    public void UpdateTeamName(Guid teamId, string newTeamName)
    {
        if (TeamAId == teamId) TeamAName = newTeamName;
        if (TeamBId == teamId) TeamBName = newTeamName;
    }

    public void ClearTeamA()
    {
        TeamAId = null;
        TeamAName = null;
        if (Status == MatchSeriesStatus.ReadyToPlay)
        {
            Status = MatchSeriesStatus.Pending;
        }
    }

    public void ClearTeamB()
    {
        TeamBId = null;
        TeamBName = null;
        if (Status == MatchSeriesStatus.ReadyToPlay)
        {
            Status = MatchSeriesStatus.Pending;
        }
    }

    private void CheckIfReady()
    {
        if (TeamAId.HasValue && TeamBId.HasValue && Status == MatchSeriesStatus.Pending)
        {
            Status = MatchSeriesStatus.ReadyToPlay;
        }
    }

    private void RecalculateScoresAndStatus()
    {
        ScoreTeamA = TeamAId.HasValue ? _games.Count(g => g.WinnerTeamId == TeamAId.Value) : 0;
        ScoreTeamB = TeamBId.HasValue ? _games.Count(g => g.WinnerTeamId == TeamBId.Value) : 0;

        if (Format == SeriesFormat.Bo2)
        {
            if (_games.Count >= 2)
            {
                if (ScoreTeamA > ScoreTeamB) FinalizeSeries(TeamAId!.Value);
                else if (ScoreTeamB > ScoreTeamA) FinalizeSeries(TeamBId!.Value);
                else
                {
                    // Empate 1x1 em MD2 mantém série concluída
                    WinnerTeamId = null;
                    LoserTeamId = null;
                    Status = MatchSeriesStatus.Completed;
                }
            }
            else
            {
                WinnerTeamId = null;
                LoserTeamId = null;
                Status = _games.Count > 0 ? MatchSeriesStatus.InProgress : MatchSeriesStatus.ReadyToPlay;
            }
        }
        else
        {
            int winsNeeded = GetWinsNeeded();
            if (ScoreTeamA >= winsNeeded)
            {
                FinalizeSeries(TeamAId!.Value);
            }
            else if (ScoreTeamB >= winsNeeded)
            {
                FinalizeSeries(TeamBId!.Value);
            }
            else
            {
                WinnerTeamId = null;
                LoserTeamId = null;
                Status = _games.Count > 0 ? MatchSeriesStatus.InProgress : MatchSeriesStatus.ReadyToPlay;
            }
        }
    }

    private void ValidateCanRecordGame(Guid winnerTeamId)
    {
        if (Status == MatchSeriesStatus.Pending || !TeamAId.HasValue || !TeamBId.HasValue)
            throw new DomainException("Não é possível registrar resultado em uma partida cujas equipes ainda não foram definidas pelos confrontos anteriores.");

        if (Status != MatchSeriesStatus.ReadyToPlay && Status != MatchSeriesStatus.InProgress)
            throw new DomainException("A série não está disponível para receber novos jogos.");

        if (winnerTeamId != TeamAId && winnerTeamId != TeamBId)
            throw new DomainException("O time vencedor do mapa deve ser uma das equipes da série.");

        Status = MatchSeriesStatus.InProgress;
    }

    private void FinalizeSeries(Guid winnerId)
    {
        WinnerTeamId = winnerId;
        LoserTeamId = winnerId == TeamAId ? TeamBId : TeamAId;
        Status = MatchSeriesStatus.Completed;
    }

    private int GetWinsNeeded() => Format switch
    {
        SeriesFormat.Bo1 => 1,
        SeriesFormat.Bo2 => 2,
        SeriesFormat.Bo3 => 2,
        SeriesFormat.Bo5 => 3,
        _ => 1
    };
}
