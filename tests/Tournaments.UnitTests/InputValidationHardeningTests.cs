using Identity.Application.Features.Members.UpdateMemberStatus;
using Tournaments.Application.Features.Draft.AddLatePlayerToPool;
using Tournaments.Application.Features.Draft.AddPlayerToPool;
using Tournaments.Application.Features.Draft.RenameTeam;
using Tournaments.Application.Features.Tournaments.AddTeamToTournament;
using Tournaments.Application.Features.Tournaments.CreateTournament;
using Tournaments.Application.Features.Tournaments.LockResultSubmission;
using Tournaments.Domain.Enums;
using Xunit;

namespace Tournaments.UnitTests;

public class InputValidationHardeningTests
{
    [Theory]
    [InlineData("A")]
    [InlineData("EquipeComNomeGiganteQuePassaDeQuarentaCha")]
    [InlineData("Time 🔥")]
    [InlineData("Команда")]
    public void RenameTeamValidator_ShouldRejectInvalidNames(string invalidName)
    {
        var validator = new RenameTeamValidator();
        var cmd = new RenameTeamCommand(Guid.NewGuid(), Guid.NewGuid(), invalidName, 1);
        var result = validator.Validate(cmd);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void RenameTeamValidator_ShouldAcceptValidPtBrName()
    {
        var validator = new RenameTeamValidator();
        var cmd = new RenameTeamCommand(Guid.NewGuid(), Guid.NewGuid(), "Campeões [BR]-1", 1);
        var result = validator.Validate(cmd);
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("EquipeComNomeGiganteQuePassaDeQuarentaCha")]
    [InlineData("Time 😀")]
    public void AddTeamToTournamentValidator_ShouldRejectInvalidNames(string invalidName)
    {
        var validator = new AddTeamToTournamentValidator();
        var cmd = new AddTeamToTournamentCommand(Guid.NewGuid(), Guid.NewGuid(), invalidName);
        var result = validator.Validate(cmd);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void CreateTournamentValidator_ShouldEnforceNameAndBannerUrl()
    {
        var validator = new CreateTournamentValidator();

        var invalidShort = new CreateTournamentCommand("AB", TournamentType.GroupStageAndPlayoffs, PlayoffFormat.SingleElimination, 4, 1, SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo5);
        Assert.False(validator.Validate(invalidShort).IsValid);

        var invalidBanner = new CreateTournamentCommand("Copa Brasil 2026", TournamentType.GroupStageAndPlayoffs, PlayoffFormat.SingleElimination, 4, 1, SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo5, BannerUrl: "javascript:alert(1)");
        Assert.False(validator.Validate(invalidBanner).IsValid);

        var validRelativeBanner = new CreateTournamentCommand("Copa Brasil 2026", TournamentType.GroupStageAndPlayoffs, PlayoffFormat.SingleElimination, 4, 1, SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo5, BannerUrl: "/uploads/banners/copa-2026.png", StartDateUtc: DateTime.UtcNow);
        Assert.True(validator.Validate(validRelativeBanner).IsValid);

        var legacyOrExternalBanners = new[]
        {
            "/banners/copa-2026.png",
            "https://evil.example.com/banner.png",
            "/uploads/banners/../secret.png",
            "/uploads/banners/sub/copa.png"
        };
        foreach (var badBanner in legacyOrExternalBanners)
        {
            var cmd = new CreateTournamentCommand("Copa Brasil 2026", TournamentType.GroupStageAndPlayoffs, PlayoffFormat.SingleElimination, 4, 1, SeriesFormat.Bo1, SeriesFormat.Bo3, SeriesFormat.Bo5, BannerUrl: badBanner);
            Assert.False(validator.Validate(cmd).IsValid);
        }
    }

    [Fact]
    public void AddPlayerAndLatePlayerValidators_ShouldEnforceLimits()
    {
        var poolValidator = new AddPlayerToPoolValidator();
        var lateValidator = new AddLatePlayerToPoolValidator();

        Assert.False(poolValidator.Validate(new AddPlayerToPoolCommand(Guid.NewGuid(), Guid.NewGuid(), "Player 🔥")).IsValid);
        Assert.False(poolValidator.Validate(new AddPlayerToPoolCommand(Guid.NewGuid(), Guid.NewGuid(), "PlayerValido", AvatarUrl: "javascript:alert(1)")).IsValid);
        Assert.True(poolValidator.Validate(new AddPlayerToPoolCommand(Guid.NewGuid(), Guid.NewGuid(), "João Silva", "76561198000000001", PreferredRole: "Carry", AvatarUrl: "https://cdn.example.com/a.png")).IsValid);

        Assert.False(lateValidator.Validate(new AddLatePlayerToPoolCommand(Guid.NewGuid(), Guid.NewGuid(), new string('a', 33))).IsValid);
        Assert.True(lateValidator.Validate(new AddLatePlayerToPoolCommand(Guid.NewGuid(), Guid.NewGuid(), "Maria_Dota")).IsValid);
    }

    [Fact]
    public void ReasonValidators_ShouldRejectOver300CharsOrEmojis()
    {
        var lockValidator = new LockResultSubmissionValidator();
        var memberValidator = new UpdateMemberStatusValidator();

        Assert.False(lockValidator.Validate(new LockResultSubmissionCommand(Guid.NewGuid(), new string('x', 301), "admin")).IsValid);
        Assert.False(lockValidator.Validate(new LockResultSubmissionCommand(Guid.NewGuid(), "Bloqueado 🚫", "admin")).IsValid);
        Assert.True(lockValidator.Validate(new LockResultSubmissionCommand(Guid.NewGuid(), "Aguardando revisão do replay.", "admin")).IsValid);

        Assert.False(memberValidator.Validate(new UpdateMemberStatusCommand(Guid.NewGuid(), false, new string('x', 301))).IsValid);
        Assert.False(memberValidator.Validate(new UpdateMemberStatusCommand(Guid.NewGuid(), false, "Banido 😡")).IsValid);
        Assert.True(memberValidator.Validate(new UpdateMemberStatusCommand(Guid.NewGuid(), false, "Conta inativa a pedido do jogador.")).IsValid);
    }
}
