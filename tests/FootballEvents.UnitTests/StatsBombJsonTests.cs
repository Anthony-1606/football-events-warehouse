using System.Text.Json;
using FluentAssertions;
using FootballEvents.Domain.StatsBomb;
using Xunit;

namespace FootballEvents.UnitTests;

public class StatsBombJsonTests
{
    [Fact]
    public void Events_FixtureFile_ParsesCommonFields()
    {
        var events = Fixtures.Events();

        events.Should().HaveCount(12);
        var pass = events.Single(e => e.Index == 3);
        pass.Id.Should().Be(Guid.Parse("00000000-0000-0000-0000-000000000003"));
        pass.Type.Should().Be(new IdName(30, "Pass"));
        pass.PossessionTeam.Should().Be(new IdName(501, "Home FC"));
        pass.Player.Should().Be(new IdName(601, "Alpha Home Player"));
        pass.Location.Should().Equal(60.0m, 40.0m);
    }

    [Fact]
    public void Event_MissingBooleanFlags_AreFalse()
    {
        var events = Fixtures.Events();

        var withoutFlags = events.Single(e => e.Index == 3);
        withoutFlags.UnderPressure.Should().BeFalse();
        withoutFlags.Counterpress.Should().BeFalse();
        withoutFlags.Pass!.Cross.Should().BeFalse();

        events.Single(e => e.Index == 4).UnderPressure.Should().BeTrue();
        events.Single(e => e.Index == 5).Pass!.Cross.Should().BeTrue();
    }

    [Fact]
    public void Event_WithoutPlayerOrLocation_ParsesThemAsNull()
    {
        var startingXi = Fixtures.Events().Single(e => e.Index == 1);

        startingXi.Player.Should().BeNull();
        startingXi.Position.Should().BeNull();
        startingXi.Location.Should().BeNull();
        startingXi.Pass.Should().BeNull();
    }

    [Fact]
    public void Shot_WithFreezeFrame_ParsesEveryPlayer()
    {
        var shot = Fixtures.Events().Single(e => e.Index == 6).Shot!;

        shot.StatsbombXg.Should().Be(0.123456789m);
        shot.EndLocation.Should().Equal(120.0m, 38.5m, 1.2m);
        shot.FreezeFrame.Should().HaveCount(3);
        shot.FreezeFrame![0].Teammate.Should().BeFalse();
        shot.FreezeFrame[0].Position.Should().Be(new IdName(1, "Goalkeeper"));
        shot.FreezeFrame[1].Teammate.Should().BeTrue();
        shot.FreezeFrame[1].Location.Should().Equal(100.0m, 30.0m);
    }

    [Fact]
    public void Event_UnmappedFields_AreKeptInExtra()
    {
        var events = Fixtures.Events();

        events.Single(e => e.Index == 11).Extra.Should().ContainKey("duel").And.HaveCount(1);
        events.Single(e => e.Index == 1).Extra.Should().ContainKey("tactics");
        events.Single(e => e.Index == 3).Extra.Should().BeNull();
    }

    [Fact]
    public void Event_CarryDribbleAndRelatedEvents_AreParsed()
    {
        var events = Fixtures.Events();

        events.Single(e => e.Index == 9).Carry!.EndLocation.Should().Equal(55.555m, 42.25m);
        var dribble = events.Single(e => e.Index == 10);
        dribble.Dribble.Should().Be(new DribbleDto { Outcome = new IdName(8, "Complete"), Nutmeg = true });
        dribble.RelatedEvents.Should().HaveCount(2);
        events.Single(e => e.Index == 2).RelatedEvents.Should().BeEmpty();
    }

    [Fact]
    public void Lineup_FixtureFile_ParsesPositionSpells()
    {
        var player = Fixtures.Lineups().SelectMany(t => t.Lineup).Single(p => p.PlayerId == 701);

        player.JerseyNumber.Should().Be(10);
        player.Positions.Should().HaveCount(2);
        player.Positions[1].Should().Be(new LineupPositionDto
        {
            PositionId = 24,
            Position = "Left Center Forward",
            From = "45:00",
            To = null,
            FromPeriod = 2,
            ToPeriod = null,
            StartReason = "Tactical Shift",
            EndReason = "Final Whistle",
        });
    }

    [Fact]
    public void Match_FixtureFile_ParsesDateKickOffAndTeams()
    {
        var match = Fixtures.Match();

        match.MatchDate.Should().Be(new DateOnly(2021, 5, 29));
        match.KickOff.Should().Be(new TimeOnly(21, 0));
        match.HomeTeam.HomeTeamName.Should().Be("Home FC");
        match.AwayTeam.Country.Should().Be(new IdName(2, "Otherland"));
        match.CompetitionStage!.Name.Should().Be("Final");
    }

    [Fact]
    public void Event_MissingRequiredField_ThrowsJsonException()
    {
        // No "type": a file with this shape is not a StatsBomb event and must not load silently.
        const string json = """
            {
              "id": "00000000-0000-0000-0000-000000000001", "index": 1, "period": 1,
              "timestamp": "00:00:00.000", "minute": 0, "second": 0, "possession": 1,
              "possession_team": { "id": 1, "name": "A" }, "play_pattern": { "id": 1, "name": "Regular Play" },
              "team": { "id": 1, "name": "A" }
            }
            """;

        var act = () => JsonSerializer.Deserialize<EventDto>(json, StatsBombJson.Options);

        act.Should().Throw<JsonException>().WithMessage("*type*");
    }

    [Fact]
    public void Event_NullForNonNullableReference_ThrowsJsonException()
    {
        const string json = """{ "id": 30, "name": null }""";

        var act = () => JsonSerializer.Deserialize<IdName>(json, StatsBombJson.Options);

        act.Should().Throw<JsonException>();
    }
}
