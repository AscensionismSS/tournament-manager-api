using BuildingBlocks.Domain;
using Tournaments.Domain.Enums;

namespace Tournaments.Domain.Entities;

public class PendingReplaySubmission : AggregateRoot<Guid>
{
    public Guid TournamentId { get; private set; }
    public Guid MatchSeriesId { get; private set; }
    public int GameNumber { get; private set; }
    public Guid SubmittedByUserId { get; private set; }
    public long DotaMatchId { get; private set; }
    public Guid WinnerTeamId { get; private set; }
    public string WinnerTeamName { get; private set; } = string.Empty;
    public long DurationSeconds { get; private set; }
    public int TeamAKills { get; private set; }
    public int TeamBKills { get; private set; }
    public string PayloadJson { get; private set; } = string.Empty;
    public PendingSubmissionStatus Status { get; private set; }
    public DateTime SubmittedAtUtc { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    public string? RejectionReason { get; private set; }

    private PendingReplaySubmission() { }

    public PendingReplaySubmission(
        Guid tournamentId,
        Guid matchSeriesId,
        int gameNumber,
        Guid submittedByUserId,
        long dotaMatchId,
        Guid winnerTeamId,
        string winnerTeamName,
        long durationSeconds,
        int teamAKills,
        int teamBKills,
        string payloadJson)
    {
        if (tournamentId == Guid.Empty)
            throw new DomainException("TournamentId inválido.");
        if (matchSeriesId == Guid.Empty)
            throw new DomainException("MatchSeriesId inválido.");
        if (gameNumber < 1)
            throw new DomainException("Número do jogo deve ser maior ou igual a 1.");
        if (submittedByUserId == Guid.Empty)
            throw new DomainException("SubmittedByUserId inválido.");
        if (string.IsNullOrWhiteSpace(payloadJson))
            throw new DomainException("Payload do replay não pode ser vazio.");

        Id = Guid.NewGuid();
        TournamentId = tournamentId;
        MatchSeriesId = matchSeriesId;
        GameNumber = gameNumber;
        SubmittedByUserId = submittedByUserId;
        DotaMatchId = dotaMatchId;
        WinnerTeamId = winnerTeamId;
        WinnerTeamName = winnerTeamName;
        DurationSeconds = durationSeconds;
        TeamAKills = teamAKills;
        TeamBKills = teamBKills;
        PayloadJson = payloadJson;
        Status = PendingSubmissionStatus.Pending;
        SubmittedAtUtc = DateTime.UtcNow;
    }

    public void Approve(Guid reviewerUserId)
    {
        if (Status != PendingSubmissionStatus.Pending)
            throw new DomainException("Esta submissão de replay já foi analisada anteriormente.");
        if (reviewerUserId == Guid.Empty)
            throw new DomainException("Identificador do administrador revisor é inválido.");

        Status = PendingSubmissionStatus.Approved;
        ReviewedByUserId = reviewerUserId;
        ReviewedAtUtc = DateTime.UtcNow;
    }

    public void Reject(Guid reviewerUserId, string? reason = null)
    {
        if (Status != PendingSubmissionStatus.Pending)
            throw new DomainException("Esta submissão de replay já foi analisada anteriormente.");
        if (reviewerUserId == Guid.Empty)
            throw new DomainException("Identificador do administrador revisor é inválido.");

        Status = PendingSubmissionStatus.Rejected;
        ReviewedByUserId = reviewerUserId;
        ReviewedAtUtc = DateTime.UtcNow;
        RejectionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    public void SupersedeByAdmin(string reason)
    {
        if (Status != PendingSubmissionStatus.Pending)
            return;

        Status = PendingSubmissionStatus.Rejected;
        ReviewedAtUtc = DateTime.UtcNow;
        RejectionReason = string.IsNullOrWhiteSpace(reason) ? "Substituído por ação administrativa direta." : reason.Trim();
    }
}
