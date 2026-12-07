using System.Data;
using Dapper;
using FootballEvents.Domain.Rows;
using Microsoft.Data.SqlClient;

namespace FootballEvents.Ingestion;

/// <summary>
/// Writes the rows of one match into the stg tables with SqlBulkCopy.
/// </summary>
internal static class MatchStaging
{
    public static async Task WriteAsync(SqlConnection connection, MatchRows rows, CancellationToken cancellationToken)
    {
        var matchId = rows.Match.MatchId;

        // Rows left behind by an earlier failed run would be loaded twice, so start from an empty staging area.
        await connection.ExecuteAsync(new CommandDefinition(
            "etl.ClearStagedMatch",
            new { MatchId = matchId },
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken));

        using var match = ToTable(
            [rows.Match],
            ("MatchId", m => m.MatchId),
            ("CompetitionId", m => m.CompetitionId),
            ("CompetitionName", m => m.CompetitionName),
            ("CompetitionCountryName", m => m.CompetitionCountryName),
            ("SeasonId", m => m.SeasonId),
            ("SeasonName", m => m.SeasonName),
            // DateTime and TimeSpan are the classic ADO.NET types for date and time columns.
            ("MatchDate", m => m.MatchDate.ToDateTime(TimeOnly.MinValue)),
            ("KickOff", m => m.KickOff?.ToTimeSpan()),
            ("HomeTeamId", m => m.HomeTeamId),
            ("AwayTeamId", m => m.AwayTeamId),
            ("HomeScore", m => m.HomeScore),
            ("AwayScore", m => m.AwayScore),
            ("MatchWeek", m => m.MatchWeek),
            ("CompetitionStage", m => m.CompetitionStage),
            ("StadiumName", m => m.StadiumName),
            ("RefereeName", m => m.RefereeName));
        await BulkCopyAsync(connection, "stg.Match", match, cancellationToken);

        using var teams = ToTable(
            rows.Teams,
            ("MatchId", _ => matchId),
            ("TeamId", t => t.TeamId),
            ("Name", t => t.Name),
            ("CountryName", t => t.CountryName));
        await BulkCopyAsync(connection, "stg.Team", teams, cancellationToken);

        using var players = ToTable(
            rows.Players,
            ("MatchId", _ => matchId),
            ("PlayerId", p => p.PlayerId),
            ("Name", p => p.Name),
            ("Nickname", p => p.Nickname),
            ("CountryName", p => p.CountryName));
        await BulkCopyAsync(connection, "stg.Player", players, cancellationToken);

        using var lookups = ToTable(
            rows.Lookups,
            ("MatchId", _ => matchId),
            ("Category", l => l.Category),
            ("LookupId", l => l.Id),
            ("Name", l => l.Name));
        await BulkCopyAsync(connection, "stg.Lookup", lookups, cancellationToken);

        using var events = ToTable(
            rows.Events,
            ("MatchId", e => e.MatchId),
            ("EventIndex", e => e.EventIndex),
            ("EventId", e => e.EventId),
            ("Period", e => e.Period),
            ("TimestampMs", e => e.TimestampMs),
            ("Minute", e => e.Minute),
            ("Second", e => e.Second),
            ("EventTypeId", e => e.EventTypeId),
            ("Possession", e => e.Possession),
            ("PossessionTeamId", e => e.PossessionTeamId),
            ("PlayPatternId", e => e.PlayPatternId),
            ("TeamId", e => e.TeamId),
            ("PlayerId", e => e.PlayerId),
            ("PositionId", e => e.PositionId),
            ("LocationX", e => e.LocationX),
            ("LocationY", e => e.LocationY),
            ("Duration", e => e.Duration),
            ("IsUnderPressure", e => e.IsUnderPressure),
            ("IsCounterpress", e => e.IsCounterpress),
            ("IsOffCamera", e => e.IsOffCamera),
            ("IsOut", e => e.IsOut));
        await BulkCopyAsync(connection, "stg.Event", events, cancellationToken);

        using var passes = ToTable(
            rows.Passes,
            ("MatchId", p => p.MatchId),
            ("EventIndex", p => p.EventIndex),
            ("RecipientId", p => p.RecipientId),
            ("Length", p => p.Length),
            ("Angle", p => p.Angle),
            ("EndX", p => p.EndX),
            ("EndY", p => p.EndY),
            ("HeightId", p => p.HeightId),
            ("BodyPartId", p => p.BodyPartId),
            ("PassTypeId", p => p.PassTypeId),
            ("OutcomeId", p => p.OutcomeId),
            ("TechniqueId", p => p.TechniqueId),
            ("IsComplete", p => p.IsComplete),
            ("IsCross", p => p.IsCross),
            ("IsSwitch", p => p.IsSwitch),
            ("IsCutBack", p => p.IsCutBack),
            ("IsShotAssist", p => p.IsShotAssist),
            ("IsGoalAssist", p => p.IsGoalAssist),
            ("IsThroughBall", p => p.IsThroughBall),
            ("IsAerialWon", p => p.IsAerialWon),
            ("IsInswinging", p => p.IsInswinging),
            ("IsOutswinging", p => p.IsOutswinging),
            ("IsNoTouch", p => p.IsNoTouch),
            ("IsDeflected", p => p.IsDeflected),
            ("IsMiscommunication", p => p.IsMiscommunication),
            ("AssistedShotId", p => p.AssistedShotId));
        await BulkCopyAsync(connection, "stg.Pass", passes, cancellationToken);

        using var shots = ToTable(
            rows.Shots,
            ("MatchId", s => s.MatchId),
            ("EventIndex", s => s.EventIndex),
            ("StatsBombXg", s => s.StatsBombXg),
            ("EndX", s => s.EndX),
            ("EndY", s => s.EndY),
            ("EndZ", s => s.EndZ),
            ("ShotTypeId", s => s.ShotTypeId),
            ("OutcomeId", s => s.OutcomeId),
            ("TechniqueId", s => s.TechniqueId),
            ("BodyPartId", s => s.BodyPartId),
            ("KeyPassId", s => s.KeyPassId),
            ("IsFirstTime", s => s.IsFirstTime),
            ("IsOneOnOne", s => s.IsOneOnOne),
            ("IsOpenGoal", s => s.IsOpenGoal),
            ("IsAerialWon", s => s.IsAerialWon),
            ("IsDeflected", s => s.IsDeflected));
        await BulkCopyAsync(connection, "stg.Shot", shots, cancellationToken);
    }

    /// <summary>
    /// Builds an in-memory table with one column per (name, value) pair.
    /// </summary>
    private static DataTable ToTable<T>(IEnumerable<T> rows, params (string Name, Func<T, object?> Value)[] columns)
    {
        var table = new DataTable();
        foreach (var (name, _) in columns)
        {
            // Untyped columns: SqlBulkCopy converts each value to the type of the destination column.
            table.Columns.Add(name, typeof(object));
        }

        foreach (var row in rows)
        {
            table.Rows.Add(columns.Select(column => column.Value(row) ?? DBNull.Value).ToArray());
        }

        return table;
    }

    private static async Task BulkCopyAsync(
        SqlConnection connection, string destinationTable, DataTable data, CancellationToken cancellationToken)
    {
        using var bulkCopy = new SqlBulkCopy(connection) { DestinationTableName = destinationTable };

        // Map by name, so the column order in C# does not have to match the table.
        foreach (DataColumn column in data.Columns)
        {
            bulkCopy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
        }

        await bulkCopy.WriteToServerAsync(data, cancellationToken);
    }
}
