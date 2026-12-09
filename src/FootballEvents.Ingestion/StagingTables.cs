using System.Data;
using FootballEvents.Domain.Rows;

namespace FootballEvents.Ingestion;

/// <summary>
/// The rows of the load as in-memory tables, one per stg table. Column names and order match the stg tables in
/// db/migrations, and the stg.*Rows table types of the TVP strategy, which are matched by position.
/// </summary>
internal static class StagingTables
{
    /// <summary>
    /// The facts of one match. Every table has MatchId, so many matches can be staged at the same time.
    /// </summary>
    public static IReadOnlyList<DataTable> ForFacts(FactRows facts) =>
    [
        new TableBuilder<EventRow>("stg.Event")
            .Column("MatchId", e => e.MatchId)
            .Column("EventIndex", e => e.EventIndex)
            .Column("EventId", e => e.EventId)
            .Column("Period", e => e.Period)
            .Column("TimestampMs", e => e.TimestampMs)
            .Column("Minute", e => e.Minute)
            .Column("Second", e => e.Second)
            .Column("EventTypeId", e => e.EventTypeId)
            .Column("Possession", e => e.Possession)
            .Column("PossessionTeamId", e => e.PossessionTeamId)
            .Column("PlayPatternId", e => e.PlayPatternId)
            .Column("TeamId", e => e.TeamId)
            .Column("PlayerId", e => e.PlayerId)
            .Column("PositionId", e => e.PositionId)
            .Column("LocationX", e => e.LocationX)
            .Column("LocationY", e => e.LocationY)
            .Column("Duration", e => e.Duration)
            .Column("IsUnderPressure", e => e.IsUnderPressure)
            .Column("IsCounterpress", e => e.IsCounterpress)
            .Column("IsOffCamera", e => e.IsOffCamera)
            .Column("IsOut", e => e.IsOut)
            .Column("ExtraJson", e => e.ExtraJson)
            .Build(facts.Events),

        new TableBuilder<PassRow>("stg.Pass")
            .Column("MatchId", p => p.MatchId)
            .Column("EventIndex", p => p.EventIndex)
            .Column("RecipientId", p => p.RecipientId)
            .Column("Length", p => p.Length)
            .Column("Angle", p => p.Angle)
            .Column("EndX", p => p.EndX)
            .Column("EndY", p => p.EndY)
            .Column("HeightId", p => p.HeightId)
            .Column("BodyPartId", p => p.BodyPartId)
            .Column("PassTypeId", p => p.PassTypeId)
            .Column("OutcomeId", p => p.OutcomeId)
            .Column("TechniqueId", p => p.TechniqueId)
            .Column("IsComplete", p => p.IsComplete)
            .Column("IsCross", p => p.IsCross)
            .Column("IsSwitch", p => p.IsSwitch)
            .Column("IsCutBack", p => p.IsCutBack)
            .Column("IsShotAssist", p => p.IsShotAssist)
            .Column("IsGoalAssist", p => p.IsGoalAssist)
            .Column("IsThroughBall", p => p.IsThroughBall)
            .Column("IsAerialWon", p => p.IsAerialWon)
            .Column("IsInswinging", p => p.IsInswinging)
            .Column("IsOutswinging", p => p.IsOutswinging)
            .Column("IsNoTouch", p => p.IsNoTouch)
            .Column("IsDeflected", p => p.IsDeflected)
            .Column("IsMiscommunication", p => p.IsMiscommunication)
            .Column("AssistedShotId", p => p.AssistedShotId)
            .Build(facts.Passes),

        new TableBuilder<ShotRow>("stg.Shot")
            .Column("MatchId", s => s.MatchId)
            .Column("EventIndex", s => s.EventIndex)
            .Column("StatsBombXg", s => s.StatsBombXg)
            .Column("EndX", s => s.EndX)
            .Column("EndY", s => s.EndY)
            .Column("EndZ", s => s.EndZ)
            .Column("ShotTypeId", s => s.ShotTypeId)
            .Column("OutcomeId", s => s.OutcomeId)
            .Column("TechniqueId", s => s.TechniqueId)
            .Column("BodyPartId", s => s.BodyPartId)
            .Column("KeyPassId", s => s.KeyPassId)
            .Column("IsFirstTime", s => s.IsFirstTime)
            .Column("IsOneOnOne", s => s.IsOneOnOne)
            .Column("IsOpenGoal", s => s.IsOpenGoal)
            .Column("IsAerialWon", s => s.IsAerialWon)
            .Column("IsDeflected", s => s.IsDeflected)
            .Build(facts.Shots),

        new TableBuilder<ShotFreezeFrameRow>("stg.ShotFreezeFrame")
            .Column("MatchId", f => f.MatchId)
            .Column("EventIndex", f => f.EventIndex)
            .Column("Seq", f => f.Seq)
            .Column("PlayerId", f => f.PlayerId)
            .Column("PositionId", f => f.PositionId)
            .Column("X", f => f.X)
            .Column("Y", f => f.Y)
            .Column("IsTeammate", f => f.IsTeammate)
            .Build(facts.ShotFreezeFrames),

        new TableBuilder<CarryRow>("stg.Carry")
            .Column("MatchId", c => c.MatchId)
            .Column("EventIndex", c => c.EventIndex)
            .Column("EndX", c => c.EndX)
            .Column("EndY", c => c.EndY)
            .Build(facts.Carries),

        new TableBuilder<DribbleRow>("stg.Dribble")
            .Column("MatchId", d => d.MatchId)
            .Column("EventIndex", d => d.EventIndex)
            .Column("OutcomeId", d => d.OutcomeId)
            .Column("IsOverrun", d => d.IsOverrun)
            .Column("IsNutmeg", d => d.IsNutmeg)
            .Column("IsNoTouch", d => d.IsNoTouch)
            .Build(facts.Dribbles),

        new TableBuilder<EventRelatedRow>("stg.EventRelated")
            .Column("MatchId", r => r.MatchId)
            .Column("EventIndex", r => r.EventIndex)
            .Column("RelatedEventIndex", r => r.RelatedEventIndex)
            .Build(facts.RelatedEvents),

        new TableBuilder<LineupRow>("stg.Lineup")
            .Column("MatchId", l => l.MatchId)
            .Column("PlayerId", l => l.PlayerId)
            .Column("TeamId", l => l.TeamId)
            .Column("JerseyNumber", l => l.JerseyNumber)
            .Build(facts.Lineups),

        new TableBuilder<LineupPositionRow>("stg.LineupPosition")
            .Column("MatchId", p => p.MatchId)
            .Column("PlayerId", p => p.PlayerId)
            .Column("Seq", p => p.Seq)
            .Column("PositionId", p => p.PositionId)
            .Column("FromSeconds", p => p.FromSeconds)
            .Column("ToSeconds", p => p.ToSeconds)
            .Column("FromPeriod", p => p.FromPeriod)
            .Column("ToPeriod", p => p.ToPeriod)
            .Column("StartReason", p => p.StartReason)
            .Column("EndReason", p => p.EndReason)
            .Build(facts.LineupPositions),
    ];

    /// <summary>
    /// The dimension rows of every match in the pre-pass. Rows keep their MatchId, so etl.LoadDimensions
    /// can pick the version from the most recent match when several matches stage the same member.
    /// </summary>
    public static IReadOnlyList<DataTable> ForDimensions(IReadOnlyList<DimensionRows> matches) =>
    [
        new TableBuilder<MatchRow>("stg.Match")
            .Column("MatchId", m => m.MatchId)
            .Column("CompetitionId", m => m.CompetitionId)
            .Column("CompetitionName", m => m.CompetitionName)
            .Column("CompetitionCountryName", m => m.CompetitionCountryName)
            .Column("SeasonId", m => m.SeasonId)
            .Column("SeasonName", m => m.SeasonName)
            // DateTime and TimeSpan are the classic ADO.NET types for date and time columns.
            .Column("MatchDate", m => m.MatchDate.ToDateTime(TimeOnly.MinValue))
            .Column("KickOff", m => m.KickOff?.ToTimeSpan())
            .Column("HomeTeamId", m => m.HomeTeamId)
            .Column("AwayTeamId", m => m.AwayTeamId)
            .Column("HomeScore", m => m.HomeScore)
            .Column("AwayScore", m => m.AwayScore)
            .Column("MatchWeek", m => m.MatchWeek)
            .Column("CompetitionStage", m => m.CompetitionStage)
            .Column("StadiumName", m => m.StadiumName)
            .Column("RefereeName", m => m.RefereeName)
            .Build(matches.Select(m => m.Match)),

        new TableBuilder<(int MatchId, TeamRow Team)>("stg.Team")
            .Column("MatchId", r => r.MatchId)
            .Column("TeamId", r => r.Team.TeamId)
            .Column("Name", r => r.Team.Name)
            .Column("CountryName", r => r.Team.CountryName)
            .Build(matches.SelectMany(m => m.Teams.Select(team => (m.Match.MatchId, team)))),

        new TableBuilder<(int MatchId, PlayerRow Player)>("stg.Player")
            .Column("MatchId", r => r.MatchId)
            .Column("PlayerId", r => r.Player.PlayerId)
            .Column("Name", r => r.Player.Name)
            .Column("Nickname", r => r.Player.Nickname)
            .Column("CountryName", r => r.Player.CountryName)
            .Build(matches.SelectMany(m => m.Players.Select(player => (m.Match.MatchId, player)))),

        new TableBuilder<(int MatchId, LookupRow Lookup)>("stg.Lookup")
            .Column("MatchId", r => r.MatchId)
            .Column("Category", r => r.Lookup.Category)
            .Column("LookupId", r => r.Lookup.Id)
            .Column("Name", r => r.Lookup.Name)
            .Build(matches.SelectMany(m => m.Lookups.Select(lookup => (m.Match.MatchId, lookup)))),
    ];
}
