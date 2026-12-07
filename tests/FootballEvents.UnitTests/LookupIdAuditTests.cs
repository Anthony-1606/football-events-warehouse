using FluentAssertions;
using FootballEvents.Domain;
using FootballEvents.Domain.StatsBomb;
using Xunit;

namespace FootballEvents.UnitTests;

public class LookupIdAuditTests
{
    [Fact]
    public void FindConflicts_SameIdDifferentNamesAcrossCategories_ReportsConflict()
    {
        var audit = new LookupIdAudit();
        audit.Add(NewEvent(new IdName(9, "Clearance")));
        audit.Add(NewEvent(new IdName(30, "Pass"), pass: NewPass(outcome: new IdName(9, "Incomplete"))));

        var conflicts = audit.FindConflicts();

        conflicts.Should().ContainSingle(c => c.Id == 9)
            .Which.Should().BeEquivalentTo(new LookupIdConflict("pass.outcome", "type", 9, ["Clearance", "Incomplete"]));
    }

    [Fact]
    public void FindConflicts_SameIdSameNameAcrossCategories_IsNotAConflict()
    {
        var audit = new LookupIdAudit();
        audit.Add(NewEvent(new IdName(30, "Pass"), pass: NewPass(type: new IdName(62, "Free Kick"))));
        audit.Add(NewEvent(new IdName(16, "Shot"), shot: NewShot(type: new IdName(62, "Free Kick"))));

        audit.FindConflicts().Should().NotContain(c => c.Id == 62);
    }

    [Fact]
    public void FindConflicts_SameIdDifferentNamesInOneCategory_ReportsConflict()
    {
        var audit = new LookupIdAudit();
        audit.Add(NewEvent(new IdName(30, "Pass")));
        audit.Add(NewEvent(new IdName(30, "Pass (renamed)")));

        audit.FindConflicts().Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new LookupIdConflict("type", "type", 30, ["Pass", "Pass (renamed)"]));
    }

    [Fact]
    public void Add_CountsEventsAndCategories()
    {
        var audit = new LookupIdAudit();
        audit.Add(NewEvent(new IdName(30, "Pass"), pass: NewPass()));

        audit.EventCount.Should().Be(1);
        audit.Categories.Should().Equal("pass.height", "play_pattern", "type");
    }

    private static EventDto NewEvent(IdName type, PassDto? pass = null, ShotDto? shot = null) => new()
    {
        Id = Guid.NewGuid(),
        Index = 1,
        Period = 1,
        Timestamp = "00:00:00.000",
        Minute = 0,
        Second = 0,
        Type = type,
        Possession = 1,
        PossessionTeam = new IdName(1, "Team"),
        PlayPattern = new IdName(1, "Regular Play"),
        Team = new IdName(1, "Team"),
        Pass = pass,
        Shot = shot,
    };

    private static PassDto NewPass(IdName? type = null, IdName? outcome = null) => new()
    {
        Length = 10m,
        Angle = 0m,
        EndLocation = [70m, 40m],
        Height = new IdName(1, "Ground Pass"),
        Type = type,
        Outcome = outcome,
    };

    private static ShotDto NewShot(IdName type) => new()
    {
        StatsbombXg = 0.1m,
        EndLocation = [120m, 40m],
        Type = type,
        Outcome = new IdName(97, "Goal"),
        Technique = new IdName(93, "Normal"),
        BodyPart = new IdName(40, "Right Foot"),
    };
}
