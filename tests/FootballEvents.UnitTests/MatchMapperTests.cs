using System.Text.Json;
using FluentAssertions;
using FootballEvents.Domain.Rows;
using FootballEvents.Domain.StatsBomb;
using Xunit;

namespace FootballEvents.UnitTests;

public class MatchMapperTests
{
    private readonly DimensionRows _dimensions = Fixtures.Dimensions();
    private readonly FactRows _facts = Fixtures.Facts();

    [Fact]
    public void MapFacts_FixtureMatch_CreatesOneRowPerEventAndDetail()
    {
        _facts.Events.Should().HaveCount(12);
        _facts.Passes.Select(p => p.EventIndex).Should().Equal(3, 5);
        _facts.Shots.Select(s => s.EventIndex).Should().Equal(6, 7);
        _facts.Carries.Select(c => c.EventIndex).Should().Equal(9);
        _facts.Dribbles.Select(d => d.EventIndex).Should().Equal(10);
        _facts.Events.Should().OnlyContain(e => e.MatchId == Fixtures.MatchId);
    }

    [Fact]
    public void MapFacts_RowCount_AddsUpEveryTable()
    {
        // 12 events + 2 passes + 2 shots + 3 freeze-frame players + 1 carry + 1 dribble
        // + 6 related links + 4 squad players + 4 position spells.
        _facts.RowCount.Should().Be(35);
    }

    [Fact]
    public void MapFacts_PassWithoutOutcome_IsComplete()
    {
        var pass = _facts.Passes.Single(p => p.EventIndex == 3);

        pass.OutcomeId.Should().BeNull();
        pass.IsComplete.Should().BeTrue();
    }

    [Fact]
    public void MapFacts_PassWithOutcome_IsNotComplete()
    {
        var pass = _facts.Passes.Single(p => p.EventIndex == 5);

        pass.OutcomeId.Should().Be(9);
        pass.IsComplete.Should().BeFalse();
        pass.IsCross.Should().BeTrue();
        pass.RecipientId.Should().BeNull();
    }

    [Fact]
    public void MapFacts_Pass_RoundsMeasuresToColumnScale()
    {
        var pass = _facts.Passes.Single(p => p.EventIndex == 3);

        pass.Length.Should().Be(10.13m);   // 10.125 rounds half away from zero
        pass.Angle.Should().Be(0.123457m);
        pass.EndX.Should().Be(70.0m);
        pass.EndY.Should().Be(41.5m);
        pass.HeightId.Should().Be(1);
        pass.PassTypeId.Should().Be(65);
    }

    [Fact]
    public void MapFacts_EventWithoutLocation_HasNullCoordinatesAndPlayer()
    {
        var startingXi = _facts.Events.Single(e => e.EventIndex == 1);

        startingXi.LocationX.Should().BeNull();
        startingXi.LocationY.Should().BeNull();
        startingXi.PlayerId.Should().BeNull();
        startingXi.PositionId.Should().BeNull();
    }

    [Fact]
    public void MapFacts_Event_ConvertsTimestampAndRoundsDuration()
    {
        var pass = _facts.Events.Single(e => e.EventIndex == 5);

        pass.TimestampMs.Should().Be(754_567);
        _facts.Events.Single(e => e.EventIndex == 3).Duration.Should().Be(1.234568m);
    }

    [Fact]
    public void MapFacts_Event_CopiesFlagsAndCoordinates()
    {
        var receipt = _facts.Events.Single(e => e.EventIndex == 4);

        receipt.IsUnderPressure.Should().BeTrue();
        receipt.IsCounterpress.Should().BeFalse();
        receipt.LocationX.Should().Be(70.0m);
        receipt.LocationY.Should().Be(41.5m);
        _facts.Events.Single(e => e.EventIndex == 8).IsCounterpress.Should().BeTrue();
    }

    [Fact]
    public void MapFacts_ShotWithHeight_KeepsXgEndZAndKeyPass()
    {
        var shot = _facts.Shots.Single(s => s.EventIndex == 6);

        shot.StatsBombXg.Should().Be(0.123457m);
        shot.EndX.Should().Be(120.0m);
        shot.EndZ.Should().Be(1.2m);
        shot.OutcomeId.Should().Be(97);
        shot.KeyPassId.Should().Be(Guid.Parse("00000000-0000-0000-0000-000000000003"));
        shot.IsFirstTime.Should().BeTrue();
    }

    [Fact]
    public void MapFacts_ShotWithTwoCoordinateEnd_HasNullEndZ()
    {
        var shot = _facts.Shots.Single(s => s.EventIndex == 7);

        shot.EndZ.Should().BeNull();
        shot.KeyPassId.Should().BeNull();
        shot.IsFirstTime.Should().BeFalse();
    }

    [Fact]
    public void MapFacts_FreezeFrame_NumbersPlayersInArrayOrder()
    {
        _facts.ShotFreezeFrames.Should().Equal(
            new ShotFreezeFrameRow(Fixtures.MatchId, 6, 1, PlayerId: 799, PositionId: 1, 118.5m, 40.0m, IsTeammate: false),
            new ShotFreezeFrameRow(Fixtures.MatchId, 6, 2, PlayerId: 601, PositionId: 13, 100.0m, 30.0m, IsTeammate: true),
            // 112.345 rounds half away from zero to the decimal(5, 2) column.
            new ShotFreezeFrameRow(Fixtures.MatchId, 6, 3, PlayerId: 702, PositionId: 3, 112.35m, 44.0m, IsTeammate: false));
    }

    [Fact]
    public void MapFacts_Carry_KeepsRoundedEndLocation()
    {
        _facts.Carries.Should().ContainSingle()
            .Which.Should().Be(new CarryRow(Fixtures.MatchId, 9, EndX: 55.56m, EndY: 42.25m));
    }

    [Fact]
    public void MapFacts_Dribble_KeepsOutcomeAndFlags()
    {
        _facts.Dribbles.Should().ContainSingle()
            .Which.Should().Be(new DribbleRow(Fixtures.MatchId, 10, OutcomeId: 8, IsOverrun: false, IsNutmeg: true, IsNoTouch: false));
    }

    [Fact]
    public void MapFacts_RelatedEvents_AreResolvedToEventIndexes()
    {
        _facts.RelatedEvents.Select(r => (r.EventIndex, r.RelatedEventIndex)).Should().Equal(
            (3, 4), (4, 3), (9, 10), (10, 9), (10, 11), (11, 10));
    }

    [Fact]
    public void MapFacts_RelatedEventOutsideTheMatch_ThrowsInvalidDataException()
    {
        var unknown = Guid.Parse("99999999-0000-0000-0000-000000000000");
        var events = Fixtures.Events();
        events[0] = events[0] with { RelatedEvents = [unknown] };

        var act = () => MatchMapper.MapFacts(Fixtures.MatchId, events, Fixtures.Lineups());

        act.Should().Throw<InvalidDataException>().WithMessage($"*{unknown}*");
    }

    [Fact]
    public void MapFacts_UnmappedDetails_GoToExtraJson()
    {
        _facts.Events.Single(e => e.EventIndex == 11).ExtraJson
            .Should().Be("""{"duel":{"type":{"id":11,"name":"Tackle"},"outcome":{"id":4,"name":"Won"}}}""");
        _facts.Events.Single(e => e.EventIndex == 1).ExtraJson
            .Should().Be("""{"tactics":{"formation":433,"lineup":[]}}""");

        // Every field of a pass event has a column or a table, so nothing is left over.
        _facts.Events.Single(e => e.EventIndex == 3).ExtraJson.Should().BeNull();
    }

    [Fact]
    public void MapFacts_ExtraJson_KeepsAccentedTextUnescaped()
    {
        const string json = """
            [{
              "id": "00000000-0000-0000-0000-000000000001", "index": 1, "period": 2, "timestamp": "00:20:00.000",
              "minute": 65, "second": 0, "type": { "id": 19, "name": "Substitution" }, "possession": 50,
              "possession_team": { "id": 1, "name": "A" }, "play_pattern": { "id": 1, "name": "Regular Play" },
              "team": { "id": 1, "name": "A" },
              "substitution": { "replacement": { "id": 5, "name": "Andrés Iniesta" }, "outcome": { "id": 103, "name": "Tactical" } }
            }]
            """;
        var events = JsonSerializer.Deserialize<List<EventDto>>(json, StatsBombJson.Options)!;

        var extraJson = MatchMapper.MapFacts(1, events, []).Events.Single().ExtraJson;

        // The default encoder would have written the é as a six-character escape sequence.
        extraJson.Should().Be(
            """{"substitution":{"replacement":{"id":5,"name":"Andrés Iniesta"},"outcome":{"id":103,"name":"Tactical"}}}""");
    }

    [Fact]
    public void MapFacts_Lineups_HaveEverySquadPlayerIncludingUnusedSubstitutes()
    {
        _facts.Lineups.Should().Equal(
            new LineupRow(Fixtures.MatchId, 601, TeamId: 501, JerseyNumber: 8),
            new LineupRow(Fixtures.MatchId, 602, TeamId: 501, JerseyNumber: 9),
            new LineupRow(Fixtures.MatchId, 603, TeamId: 501, JerseyNumber: 12),
            new LineupRow(Fixtures.MatchId, 701, TeamId: 502, JerseyNumber: 10));
    }

    [Fact]
    public void MapFacts_LineupPositions_ConvertTheClockAndKeepOpenEnds()
    {
        var substituted = _facts.LineupPositions.Single(p => p.PlayerId == 601);
        substituted.FromSeconds.Should().Be(0);
        substituted.ToSeconds.Should().Be((92 * 60) + 18);
        substituted.ToPeriod.Should().Be(2);
        substituted.EndReason.Should().Be("Substitution - Off (Tactical)");

        var untilTheEnd = _facts.LineupPositions.Single(p => p.PlayerId == 602);
        untilTheEnd.ToSeconds.Should().BeNull();
        untilTheEnd.ToPeriod.Should().BeNull();

        _facts.LineupPositions.Where(p => p.PlayerId == 701).Select(p => (p.Seq, p.PositionId, p.FromSeconds))
            .Should().Equal((1, 23, 0), (2, 24, 45 * 60));
        _facts.LineupPositions.Should().NotContain(p => p.PlayerId == 603);
    }

    [Fact]
    public void MapDimensions_Match_CopiesCompetitionSeasonAndTeams()
    {
        _dimensions.Match.CompetitionName.Should().Be("Fixture Cup");
        _dimensions.Match.SeasonName.Should().Be("2020/2021");
        _dimensions.Match.HomeScore.Should().Be(1);
        _dimensions.Match.StadiumName.Should().Be("Fixture Stadium");
        _dimensions.Teams.Should().BeEquivalentTo(
        [
            new TeamRow(501, "Home FC", "Testland"),
            new TeamRow(502, "Away United", "Otherland"),
        ]);
    }

    [Fact]
    public void MapDimensions_Players_UseLineupAndAddPlayersOnlySeenInEvents()
    {
        _dimensions.Players.Should().BeEquivalentTo(
        [
            new PlayerRow(601, "Alpha Home Player", null, "Testland"),
            new PlayerRow(602, "Bravo Home Striker", "Bravo", "Testland"),
            new PlayerRow(603, "Foxtrot Home Substitute", null, "Testland"),
            new PlayerRow(701, "Charlie Away Forward", "Charlie", "Otherland"),
            // Not in the lineup file, but an event points to him, so the foreign key needs the row.
            new PlayerRow(799, "Delta Away Keeper", null, null),
            // Only in a shot's freeze frame: core.ShotFreezeFrame has a foreign key to core.Player too.
            new PlayerRow(702, "Echo Away Defender", null, null),
        ]);
    }

    [Fact]
    public void MapDimensions_Lookups_GroupCatalogsAndRemoveDuplicates()
    {
        var attributes = _dimensions.Lookups.Where(l => l.Category == LookupCategory.EventAttribute).ToList();

        // "Right Foot" is used by a pass and by two shots but appears once.
        attributes.Should().ContainSingle(l => l.Id == 40).Which.Name.Should().Be("Right Foot");
        attributes.Should().Contain(new LookupRow(LookupCategory.EventAttribute, 9, "Incomplete"));

        // Id 9 is also a play pattern ("From Kick Off"): a different catalog, so both rows exist.
        _dimensions.Lookups.Should().Contain(new LookupRow(LookupCategory.PlayPattern, 9, "From Kick Off"));
        _dimensions.Lookups.Should().OnlyHaveUniqueItems();
        _dimensions.Lookups.Where(l => l.Category == LookupCategory.EventType).Should().HaveCount(10);
    }

    [Fact]
    public void MapDimensions_Lookups_IncludeEveryCatalogTheFactsPointTo()
    {
        _dimensions.Lookups.Should().Contain(
        [
            new LookupRow(LookupCategory.EventAttribute, 8, "Complete"),           // dribble outcome
            new LookupRow(LookupCategory.Position, 3, "Right Center Back"),       // only in a freeze frame
            new LookupRow(LookupCategory.Position, 24, "Left Center Forward"),    // only in the lineup file
        ]);

        // The duel's type and outcome stay inside ExtraJson: they have no table, so no catalog row.
        _dimensions.Lookups.Should().NotContain(l => l.Name == "Tackle");
    }
}
