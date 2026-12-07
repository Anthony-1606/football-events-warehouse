using FluentAssertions;
using FootballEvents.Domain.Rows;
using Xunit;

namespace FootballEvents.UnitTests;

public class MatchMapperTests
{
    private readonly MatchRows _rows = Fixtures.MappedMatch();

    [Fact]
    public void Map_FixtureMatch_CreatesOneRowPerEventPassAndShot()
    {
        _rows.Events.Should().HaveCount(9);
        _rows.Passes.Select(p => p.EventIndex).Should().Equal(3, 5);
        _rows.Shots.Select(s => s.EventIndex).Should().Equal(6, 7);
        _rows.Events.Should().OnlyContain(e => e.MatchId == Fixtures.MatchId);
    }

    [Fact]
    public void Map_PassWithoutOutcome_IsComplete()
    {
        var pass = _rows.Passes.Single(p => p.EventIndex == 3);

        pass.OutcomeId.Should().BeNull();
        pass.IsComplete.Should().BeTrue();
    }

    [Fact]
    public void Map_PassWithOutcome_IsNotComplete()
    {
        var pass = _rows.Passes.Single(p => p.EventIndex == 5);

        pass.OutcomeId.Should().Be(9);
        pass.IsComplete.Should().BeFalse();
        pass.IsCross.Should().BeTrue();
        pass.RecipientId.Should().BeNull();
    }

    [Fact]
    public void Map_Pass_RoundsMeasuresToColumnScale()
    {
        var pass = _rows.Passes.Single(p => p.EventIndex == 3);

        pass.Length.Should().Be(10.13m);   // 10.125 rounds half away from zero
        pass.Angle.Should().Be(0.123457m);
        pass.EndX.Should().Be(70.0m);
        pass.EndY.Should().Be(41.5m);
        pass.HeightId.Should().Be(1);
        pass.PassTypeId.Should().Be(65);
    }

    [Fact]
    public void Map_EventWithoutLocation_HasNullCoordinatesAndPlayer()
    {
        var startingXi = _rows.Events.Single(e => e.EventIndex == 1);

        startingXi.LocationX.Should().BeNull();
        startingXi.LocationY.Should().BeNull();
        startingXi.PlayerId.Should().BeNull();
        startingXi.PositionId.Should().BeNull();
    }

    [Fact]
    public void Map_Event_ConvertsTimestampAndRoundsDuration()
    {
        var pass = _rows.Events.Single(e => e.EventIndex == 5);

        pass.TimestampMs.Should().Be(754_567);
        _rows.Events.Single(e => e.EventIndex == 3).Duration.Should().Be(1.234568m);
    }

    [Fact]
    public void Map_Event_CopiesFlagsAndCoordinates()
    {
        var receipt = _rows.Events.Single(e => e.EventIndex == 4);

        receipt.IsUnderPressure.Should().BeTrue();
        receipt.IsCounterpress.Should().BeFalse();
        receipt.LocationX.Should().Be(70.0m);
        receipt.LocationY.Should().Be(41.5m);
        _rows.Events.Single(e => e.EventIndex == 8).IsCounterpress.Should().BeTrue();
    }

    [Fact]
    public void Map_ShotWithHeight_KeepsXgEndZAndKeyPass()
    {
        var shot = _rows.Shots.Single(s => s.EventIndex == 6);

        shot.StatsBombXg.Should().Be(0.123457m);
        shot.EndX.Should().Be(120.0m);
        shot.EndZ.Should().Be(1.2m);
        shot.OutcomeId.Should().Be(97);
        shot.KeyPassId.Should().Be(Guid.Parse("00000000-0000-0000-0000-000000000003"));
        shot.IsFirstTime.Should().BeTrue();
    }

    [Fact]
    public void Map_ShotWithTwoCoordinateEnd_HasNullEndZ()
    {
        var shot = _rows.Shots.Single(s => s.EventIndex == 7);

        shot.EndZ.Should().BeNull();
        shot.KeyPassId.Should().BeNull();
        shot.IsFirstTime.Should().BeFalse();
    }

    [Fact]
    public void Map_Match_CopiesCompetitionSeasonAndTeams()
    {
        _rows.Match.CompetitionName.Should().Be("Fixture Cup");
        _rows.Match.SeasonName.Should().Be("2020/2021");
        _rows.Match.HomeScore.Should().Be(1);
        _rows.Match.StadiumName.Should().Be("Fixture Stadium");
        _rows.Teams.Should().BeEquivalentTo(
        [
            new TeamRow(501, "Home FC", "Testland"),
            new TeamRow(502, "Away United", "Otherland"),
        ]);
    }

    [Fact]
    public void Map_Players_UsesLineupAndAddsPlayersOnlySeenInEvents()
    {
        _rows.Players.Should().BeEquivalentTo(
        [
            new PlayerRow(601, "Alpha Home Player", null, "Testland"),
            new PlayerRow(602, "Bravo Home Striker", "Bravo", "Testland"),
            new PlayerRow(701, "Charlie Away Forward", "Charlie", "Otherland"),
            // Not in the lineup file, but an event points to him, so the foreign key needs the row.
            new PlayerRow(799, "Delta Away Keeper", null, null),
        ]);
    }

    [Fact]
    public void Map_Lookups_GroupsCatalogsAndRemovesDuplicates()
    {
        var attributes = _rows.Lookups.Where(l => l.Category == LookupCategory.EventAttribute).ToList();

        // "Right Foot" is used by a pass and by two shots but appears once.
        attributes.Should().ContainSingle(l => l.Id == 40).Which.Name.Should().Be("Right Foot");
        attributes.Should().Contain(new LookupRow(LookupCategory.EventAttribute, 9, "Incomplete"));

        // Id 9 is also a play pattern ("From Kick Off"): a different catalog, so both rows exist.
        _rows.Lookups.Should().Contain(new LookupRow(LookupCategory.PlayPattern, 9, "From Kick Off"));
        _rows.Lookups.Should().OnlyHaveUniqueItems();
        _rows.Lookups.Where(l => l.Category == LookupCategory.EventType).Should().HaveCount(7);
    }
}
