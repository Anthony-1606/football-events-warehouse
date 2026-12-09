using FluentAssertions;
using FootballEvents.Domain;
using FootballEvents.Domain.StatsBomb;
using Xunit;

namespace FootballEvents.UnitTests;

public class DownloadScopeTests
{
    // Season 27 exists in two competitions, as in the real competitions.json.
    private static readonly List<CompetitionDto> Competitions =
    [
        NewCompetition(16, 4),
        NewCompetition(11, 90),
        NewCompetition(2, 27),
        NewCompetition(11, 27),
        NewCompetition(16, 41),
    ];

    [Fact]
    public void Resolve_EntryWithoutSeason_SelectsEverySeasonOfTheCompetition()
    {
        var seasons = DownloadScope.Resolve(Competitions, [new ScopeEntry(11, null)]);

        seasons.Select(s => s.SeasonId).Should().Equal(90, 27);
    }

    [Fact]
    public void Resolve_EntryWithSeason_SelectsOnlyThatCompetitionAndSeason()
    {
        var seasons = DownloadScope.Resolve(Competitions, [new ScopeEntry(2, 27)]);

        seasons.Should().ContainSingle().Which.CompetitionId.Should().Be(2);
    }

    [Fact]
    public void Resolve_SeveralEntries_KeepTheOrderOfCompetitionsJson()
    {
        var seasons = DownloadScope.Resolve(Competitions, [new ScopeEntry(2, 27), new ScopeEntry(16, null)]);

        seasons.Select(s => (s.CompetitionId, s.SeasonId)).Should().Equal((16, 4), (2, 27), (16, 41));
    }

    [Fact]
    public void Resolve_EntryThatSelectsNothing_Throws()
    {
        var act = () => DownloadScope.Resolve(Competitions, [new ScopeEntry(11, null), new ScopeEntry(2, 44)]);

        act.Should().Throw<InvalidOperationException>().WithMessage("*competition 2 season 44*");
    }

    private static CompetitionDto NewCompetition(int competitionId, int seasonId) => new()
    {
        CompetitionId = competitionId,
        SeasonId = seasonId,
        CompetitionName = $"Competition {competitionId}",
        SeasonName = $"Season {seasonId}",
    };
}
