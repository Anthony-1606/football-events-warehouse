-- Procedures used by the `load` command (ADR 0004).
-- A procedure must be the only statement in its batch, hence the GO separators (DbUp splits on them).

CREATE OR ALTER PROCEDURE etl.ClearStagedMatch
    @MatchId int
AS
BEGIN
    SET NOCOUNT ON;

    DELETE FROM stg.Shot   WHERE MatchId = @MatchId;
    DELETE FROM stg.Pass   WHERE MatchId = @MatchId;
    DELETE FROM stg.Event  WHERE MatchId = @MatchId;
    DELETE FROM stg.Lookup WHERE MatchId = @MatchId;
    DELETE FROM stg.Player WHERE MatchId = @MatchId;
    DELETE FROM stg.Team   WHERE MatchId = @MatchId;
    DELETE FROM stg.Match  WHERE MatchId = @MatchId;
END;
GO

-- Moves one staged match into core in a single transaction:
--   1. dimensions are upserted with MERGE (insert new members, update changed names, never delete);
--   2. the match's facts are replaced (DELETE + INSERT by MatchId);
--   3. the staged rows are cleared and the load is logged.
-- Returns one row with the number of fact rows inserted.
CREATE OR ALTER PROCEDURE etl.LoadMatch
    @MatchId         int,
    @FileSha256      binary(32),
    @ClientElapsedMs int  -- time .NET spent reading, mapping and staging the match
AS
BEGIN
    SET NOCOUNT ON;
    -- Any error rolls back the whole transaction, so a match is either fully loaded or not at all.
    SET XACT_ABORT ON;

    -- Durations are measured as deltas on each side (here and in .NET) because the host clock and
    -- the container clock can drift apart.
    DECLARE @StartedAt datetime2(3) = SYSUTCDATETIME();
    DECLARE @EventRows int, @PassRows int, @ShotRows int;

    IF NOT EXISTS (SELECT 1 FROM stg.Match WHERE MatchId = @MatchId)
        THROW 50001, 'The match has no staged rows. Stage it before calling etl.LoadMatch.', 1;

    -- The loader keeps an id that arrives with two names as two rows (ADR 0003). Reject it here:
    -- a MERGE could otherwise apply one of the names silently.
    IF EXISTS (SELECT 1 FROM stg.Lookup WHERE MatchId = @MatchId GROUP BY Category, LookupId HAVING COUNT(*) > 1)
        THROW 50002, 'A catalog id has more than one name in this match (see ADR 0003).', 1;

    BEGIN TRANSACTION;

    -- 1. Dimensions, parents before children because of the foreign keys.
    --    WITH (HOLDLOCK) makes each MERGE an atomic upsert: no other session can insert the same key
    --    between the "does it exist?" check and the insert.
    --    "EXISTS (SELECT source EXCEPT SELECT target)" is a NULL-safe "has any column changed?" test,
    --    so unchanged rows are not rewritten.

    MERGE core.Competition WITH (HOLDLOCK) AS t
    USING (SELECT CompetitionId, CompetitionName, CompetitionCountryName FROM stg.Match WHERE MatchId = @MatchId) AS s
        ON t.CompetitionId = s.CompetitionId
    WHEN MATCHED AND EXISTS (SELECT s.CompetitionName, s.CompetitionCountryName EXCEPT SELECT t.Name, t.CountryName) THEN
        UPDATE SET Name = s.CompetitionName, CountryName = s.CompetitionCountryName
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (CompetitionId, Name, CountryName) VALUES (s.CompetitionId, s.CompetitionName, s.CompetitionCountryName);

    MERGE core.Season WITH (HOLDLOCK) AS t
    USING (SELECT SeasonId, SeasonName FROM stg.Match WHERE MatchId = @MatchId) AS s
        ON t.SeasonId = s.SeasonId
    WHEN MATCHED AND EXISTS (SELECT s.SeasonName EXCEPT SELECT t.Name) THEN
        UPDATE SET Name = s.SeasonName
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (SeasonId, Name) VALUES (s.SeasonId, s.SeasonName);

    MERGE core.CompetitionSeason WITH (HOLDLOCK) AS t
    USING (SELECT CompetitionId, SeasonId FROM stg.Match WHERE MatchId = @MatchId) AS s
        ON t.CompetitionId = s.CompetitionId AND t.SeasonId = s.SeasonId
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (CompetitionId, SeasonId) VALUES (s.CompetitionId, s.SeasonId);

    MERGE core.Team WITH (HOLDLOCK) AS t
    USING (SELECT TeamId, Name, CountryName FROM stg.Team WHERE MatchId = @MatchId) AS s
        ON t.TeamId = s.TeamId
    WHEN MATCHED AND EXISTS (SELECT s.Name, s.CountryName EXCEPT SELECT t.Name, t.CountryName) THEN
        UPDATE SET Name = s.Name, CountryName = s.CountryName
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (TeamId, Name, CountryName) VALUES (s.TeamId, s.Name, s.CountryName);

    MERGE core.Player WITH (HOLDLOCK) AS t
    USING (SELECT PlayerId, Name, Nickname, CountryName FROM stg.Player WHERE MatchId = @MatchId) AS s
        ON t.PlayerId = s.PlayerId
    WHEN MATCHED AND EXISTS (SELECT s.Name, s.Nickname, s.CountryName EXCEPT SELECT t.Name, t.Nickname, t.CountryName) THEN
        UPDATE SET Name = s.Name, Nickname = s.Nickname, CountryName = s.CountryName
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (PlayerId, Name, Nickname, CountryName) VALUES (s.PlayerId, s.Name, s.Nickname, s.CountryName);

    -- Catalogs: the category strings match FootballEvents.Domain.Rows.LookupCategory.
    MERGE core.EventType WITH (HOLDLOCK) AS t
    USING (SELECT LookupId, Name FROM stg.Lookup WHERE MatchId = @MatchId AND Category = 'EventType') AS s
        ON t.EventTypeId = s.LookupId
    WHEN MATCHED AND EXISTS (SELECT s.Name EXCEPT SELECT t.Name) THEN
        UPDATE SET Name = s.Name
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (EventTypeId, Name) VALUES (s.LookupId, s.Name);

    MERGE core.PlayPattern WITH (HOLDLOCK) AS t
    USING (SELECT LookupId, Name FROM stg.Lookup WHERE MatchId = @MatchId AND Category = 'PlayPattern') AS s
        ON t.PlayPatternId = s.LookupId
    WHEN MATCHED AND EXISTS (SELECT s.Name EXCEPT SELECT t.Name) THEN
        UPDATE SET Name = s.Name
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (PlayPatternId, Name) VALUES (s.LookupId, s.Name);

    MERGE core.Position WITH (HOLDLOCK) AS t
    USING (SELECT LookupId, Name FROM stg.Lookup WHERE MatchId = @MatchId AND Category = 'Position') AS s
        ON t.PositionId = s.LookupId
    WHEN MATCHED AND EXISTS (SELECT s.Name EXCEPT SELECT t.Name) THEN
        UPDATE SET Name = s.Name
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (PositionId, Name) VALUES (s.LookupId, s.Name);

    MERGE core.EventAttribute WITH (HOLDLOCK) AS t
    USING (SELECT LookupId, Name FROM stg.Lookup WHERE MatchId = @MatchId AND Category = 'EventAttribute') AS s
        ON t.AttributeId = s.LookupId
    WHEN MATCHED AND EXISTS (SELECT s.Name EXCEPT SELECT t.Name) THEN
        UPDATE SET Name = s.Name
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (AttributeId, Name) VALUES (s.LookupId, s.Name);

    MERGE core.Match WITH (HOLDLOCK) AS t
    USING
    (
        SELECT MatchId, CompetitionId, SeasonId, MatchDate, KickOff, HomeTeamId, AwayTeamId,
               HomeScore, AwayScore, MatchWeek, CompetitionStage, StadiumName, RefereeName
        FROM stg.Match
        WHERE MatchId = @MatchId
    ) AS s
        ON t.MatchId = s.MatchId
    WHEN MATCHED AND EXISTS
    (
        SELECT s.CompetitionId, s.SeasonId, s.MatchDate, s.KickOff, s.HomeTeamId, s.AwayTeamId,
               s.HomeScore, s.AwayScore, s.MatchWeek, s.CompetitionStage, s.StadiumName, s.RefereeName
        EXCEPT
        SELECT t.CompetitionId, t.SeasonId, t.MatchDate, t.KickOff, t.HomeTeamId, t.AwayTeamId,
               t.HomeScore, t.AwayScore, t.MatchWeek, t.CompetitionStage, t.StadiumName, t.RefereeName
    ) THEN
        UPDATE SET
            CompetitionId = s.CompetitionId, SeasonId = s.SeasonId, MatchDate = s.MatchDate, KickOff = s.KickOff,
            HomeTeamId = s.HomeTeamId, AwayTeamId = s.AwayTeamId, HomeScore = s.HomeScore, AwayScore = s.AwayScore,
            MatchWeek = s.MatchWeek, CompetitionStage = s.CompetitionStage, StadiumName = s.StadiumName,
            RefereeName = s.RefereeName
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (MatchId, CompetitionId, SeasonId, MatchDate, KickOff, HomeTeamId, AwayTeamId,
                HomeScore, AwayScore, MatchWeek, CompetitionStage, StadiumName, RefereeName)
        VALUES (s.MatchId, s.CompetitionId, s.SeasonId, s.MatchDate, s.KickOff, s.HomeTeamId, s.AwayTeamId,
                s.HomeScore, s.AwayScore, s.MatchWeek, s.CompetitionStage, s.StadiumName, s.RefereeName);

    -- 2. Facts: replace the whole match. Children are deleted first because of the foreign keys.
    DELETE FROM core.Shot  WHERE MatchId = @MatchId;
    DELETE FROM core.Pass  WHERE MatchId = @MatchId;
    DELETE FROM core.Event WHERE MatchId = @MatchId;

    INSERT INTO core.Event
        (MatchId, EventIndex, EventId, Period, TimestampMs, Minute, Second, EventTypeId, Possession,
         PossessionTeamId, PlayPatternId, TeamId, PlayerId, PositionId, LocationX, LocationY, Duration,
         IsUnderPressure, IsCounterpress, IsOffCamera, IsOut)
    SELECT MatchId, EventIndex, EventId, Period, TimestampMs, Minute, Second, EventTypeId, Possession,
           PossessionTeamId, PlayPatternId, TeamId, PlayerId, PositionId, LocationX, LocationY, Duration,
           IsUnderPressure, IsCounterpress, IsOffCamera, IsOut
    FROM stg.Event
    WHERE MatchId = @MatchId;
    SET @EventRows = @@ROWCOUNT;

    INSERT INTO core.Pass
        (MatchId, EventIndex, RecipientId, Length, Angle, EndX, EndY, HeightId, BodyPartId, PassTypeId,
         OutcomeId, TechniqueId, IsComplete, IsCross, IsSwitch, IsCutBack, IsShotAssist, IsGoalAssist,
         IsThroughBall, IsAerialWon, IsInswinging, IsOutswinging, IsNoTouch, IsDeflected, IsMiscommunication,
         AssistedShotId)
    SELECT MatchId, EventIndex, RecipientId, Length, Angle, EndX, EndY, HeightId, BodyPartId, PassTypeId,
           OutcomeId, TechniqueId, IsComplete, IsCross, IsSwitch, IsCutBack, IsShotAssist, IsGoalAssist,
           IsThroughBall, IsAerialWon, IsInswinging, IsOutswinging, IsNoTouch, IsDeflected, IsMiscommunication,
           AssistedShotId
    FROM stg.Pass
    WHERE MatchId = @MatchId;
    SET @PassRows = @@ROWCOUNT;

    INSERT INTO core.Shot
        (MatchId, EventIndex, StatsBombXg, EndX, EndY, EndZ, ShotTypeId, OutcomeId, TechniqueId, BodyPartId,
         KeyPassId, IsFirstTime, IsOneOnOne, IsOpenGoal, IsAerialWon, IsDeflected)
    SELECT MatchId, EventIndex, StatsBombXg, EndX, EndY, EndZ, ShotTypeId, OutcomeId, TechniqueId, BodyPartId,
           KeyPassId, IsFirstTime, IsOneOnOne, IsOpenGoal, IsAerialWon, IsDeflected
    FROM stg.Shot
    WHERE MatchId = @MatchId;
    SET @ShotRows = @@ROWCOUNT;

    -- 3. Bookkeeping, inside the same transaction so the log never claims a load that was rolled back.
    EXEC etl.ClearStagedMatch @MatchId = @MatchId;

    INSERT INTO etl.LoadLog (MatchId, FileSha256, Status, LoadedAtUtc, DurationMs, EventRows, PassRows, ShotRows)
    VALUES (@MatchId, @FileSha256, 'Succeeded', SYSUTCDATETIME(),
            @ClientElapsedMs + DATEDIFF(millisecond, @StartedAt, SYSUTCDATETIME()),
            @EventRows, @PassRows, @ShotRows);

    COMMIT TRANSACTION;

    SELECT @EventRows AS EventRows, @PassRows AS PassRows, @ShotRows AS ShotRows;
END;
GO
