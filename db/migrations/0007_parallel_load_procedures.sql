-- Phase 2: the load is split in two steps (ADR 0006).
--   1. etl.LoadDimensions: one pre-pass, in one session, merges the shared rows of every match being loaded.
--   2. etl.LoadMatchFacts: one call per match, many at a time, each replacing only its own match's rows.
-- etl.LoadMatch (Phase 1) did both for one match; it is replaced by the two procedures.

DROP PROCEDURE IF EXISTS etl.LoadMatch;
GO

-- Only the single-threaded pre-pass writes the dimension staging tables, so they are emptied whole.
CREATE OR ALTER PROCEDURE etl.ClearStagedDimensions
AS
BEGIN
    SET NOCOUNT ON;

    TRUNCATE TABLE stg.Lookup;
    TRUNCATE TABLE stg.Player;
    TRUNCATE TABLE stg.Team;
    TRUNCATE TABLE stg.Match;
END;
GO

-- The fact staging rows of one match. Other matches being loaded at the same time are not touched.
CREATE OR ALTER PROCEDURE etl.ClearStagedMatch
    @MatchId int
AS
BEGIN
    SET NOCOUNT ON;

    DELETE FROM stg.LineupPosition  WHERE MatchId = @MatchId;
    DELETE FROM stg.Lineup          WHERE MatchId = @MatchId;
    DELETE FROM stg.EventRelated    WHERE MatchId = @MatchId;
    DELETE FROM stg.ShotFreezeFrame WHERE MatchId = @MatchId;
    DELETE FROM stg.Dribble         WHERE MatchId = @MatchId;
    DELETE FROM stg.Carry           WHERE MatchId = @MatchId;
    DELETE FROM stg.Shot            WHERE MatchId = @MatchId;
    DELETE FROM stg.Pass            WHERE MatchId = @MatchId;
    DELETE FROM stg.Event           WHERE MatchId = @MatchId;
END;
GO

-- Merges every staged dimension row into core in one transaction: competitions, seasons, teams, players,
-- catalogs and the match rows. New members are inserted, changed names are updated, nothing is deleted.
-- A member staged by several matches (a player who played 38 games) takes the values of the most recent match.
CREATE OR ALTER PROCEDURE etl.LoadDimensions
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- One id with two names in one catalog would make a MERGE apply one of them silently (ADR 0003).
    DECLARE @Conflict nvarchar(1000) =
    (
        SELECT TOP (1) CONCAT(Category, N' id ', LookupId, N' = ', STRING_AGG(Name, N' | '))
        FROM (SELECT DISTINCT Category, LookupId, Name FROM stg.Lookup) AS d
        GROUP BY Category, LookupId
        HAVING COUNT(*) > 1
    );
    IF @Conflict IS NOT NULL
    BEGIN
        DECLARE @Message nvarchar(2048) = CONCAT(N'A catalog id has more than one name (see ADR 0003): ', @Conflict);
        THROW 50002, @Message, 1;
    END;

    BEGIN TRANSACTION;

    -- WITH (HOLDLOCK) makes each MERGE an atomic upsert, and "EXISTS (SELECT source EXCEPT SELECT target)"
    -- is a NULL-safe "has any column changed?" test, as in Phase 1 (ADR 0004). Parents go before children
    -- because of the foreign keys. ROW_NUMBER picks the most recent version of each member.

    WITH Latest AS
    (
        SELECT CompetitionId, CompetitionName, CompetitionCountryName,
               ROW_NUMBER() OVER (PARTITION BY CompetitionId ORDER BY MatchDate DESC, MatchId DESC) AS Recency
        FROM stg.Match
    )
    MERGE core.Competition WITH (HOLDLOCK) AS t
    USING (SELECT CompetitionId, CompetitionName, CompetitionCountryName FROM Latest WHERE Recency = 1) AS s
        ON t.CompetitionId = s.CompetitionId
    WHEN MATCHED AND EXISTS (SELECT s.CompetitionName, s.CompetitionCountryName EXCEPT SELECT t.Name, t.CountryName) THEN
        UPDATE SET Name = s.CompetitionName, CountryName = s.CompetitionCountryName
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (CompetitionId, Name, CountryName) VALUES (s.CompetitionId, s.CompetitionName, s.CompetitionCountryName);

    WITH Latest AS
    (
        SELECT SeasonId, SeasonName,
               ROW_NUMBER() OVER (PARTITION BY SeasonId ORDER BY MatchDate DESC, MatchId DESC) AS Recency
        FROM stg.Match
    )
    MERGE core.Season WITH (HOLDLOCK) AS t
    USING (SELECT SeasonId, SeasonName FROM Latest WHERE Recency = 1) AS s
        ON t.SeasonId = s.SeasonId
    WHEN MATCHED AND EXISTS (SELECT s.SeasonName EXCEPT SELECT t.Name) THEN
        UPDATE SET Name = s.SeasonName
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (SeasonId, Name) VALUES (s.SeasonId, s.SeasonName);

    MERGE core.CompetitionSeason WITH (HOLDLOCK) AS t
    USING (SELECT DISTINCT CompetitionId, SeasonId FROM stg.Match) AS s
        ON t.CompetitionId = s.CompetitionId AND t.SeasonId = s.SeasonId
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (CompetitionId, SeasonId) VALUES (s.CompetitionId, s.SeasonId);

    WITH Latest AS
    (
        SELECT t.TeamId, t.Name, t.CountryName,
               ROW_NUMBER() OVER (PARTITION BY t.TeamId ORDER BY m.MatchDate DESC, m.MatchId DESC) AS Recency
        FROM stg.Team AS t
        JOIN stg.Match AS m ON m.MatchId = t.MatchId
    )
    MERGE core.Team WITH (HOLDLOCK) AS t
    USING (SELECT TeamId, Name, CountryName FROM Latest WHERE Recency = 1) AS s
        ON t.TeamId = s.TeamId
    WHEN MATCHED AND EXISTS (SELECT s.Name, s.CountryName EXCEPT SELECT t.Name, t.CountryName) THEN
        UPDATE SET Name = s.Name, CountryName = s.CountryName
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (TeamId, Name, CountryName) VALUES (s.TeamId, s.Name, s.CountryName);

    WITH Latest AS
    (
        SELECT p.PlayerId, p.Name, p.Nickname, p.CountryName,
               ROW_NUMBER() OVER (PARTITION BY p.PlayerId ORDER BY m.MatchDate DESC, m.MatchId DESC) AS Recency
        FROM stg.Player AS p
        JOIN stg.Match AS m ON m.MatchId = p.MatchId
    )
    MERGE core.Player WITH (HOLDLOCK) AS t
    USING (SELECT PlayerId, Name, Nickname, CountryName FROM Latest WHERE Recency = 1) AS s
        ON t.PlayerId = s.PlayerId
    WHEN MATCHED AND EXISTS (SELECT s.Name, s.Nickname, s.CountryName EXCEPT SELECT t.Name, t.Nickname, t.CountryName) THEN
        UPDATE SET Name = s.Name, Nickname = s.Nickname, CountryName = s.CountryName
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (PlayerId, Name, Nickname, CountryName) VALUES (s.PlayerId, s.Name, s.Nickname, s.CountryName);

    -- Catalogs: the conflict check above guarantees one name per id. The category strings match
    -- FootballEvents.Domain.Rows.LookupCategory.
    MERGE core.EventType WITH (HOLDLOCK) AS t
    USING (SELECT DISTINCT LookupId, Name FROM stg.Lookup WHERE Category = 'EventType') AS s
        ON t.EventTypeId = s.LookupId
    WHEN MATCHED AND EXISTS (SELECT s.Name EXCEPT SELECT t.Name) THEN
        UPDATE SET Name = s.Name
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (EventTypeId, Name) VALUES (s.LookupId, s.Name);

    MERGE core.PlayPattern WITH (HOLDLOCK) AS t
    USING (SELECT DISTINCT LookupId, Name FROM stg.Lookup WHERE Category = 'PlayPattern') AS s
        ON t.PlayPatternId = s.LookupId
    WHEN MATCHED AND EXISTS (SELECT s.Name EXCEPT SELECT t.Name) THEN
        UPDATE SET Name = s.Name
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (PlayPatternId, Name) VALUES (s.LookupId, s.Name);

    MERGE core.Position WITH (HOLDLOCK) AS t
    USING (SELECT DISTINCT LookupId, Name FROM stg.Lookup WHERE Category = 'Position') AS s
        ON t.PositionId = s.LookupId
    WHEN MATCHED AND EXISTS (SELECT s.Name EXCEPT SELECT t.Name) THEN
        UPDATE SET Name = s.Name
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (PositionId, Name) VALUES (s.LookupId, s.Name);

    MERGE core.EventAttribute WITH (HOLDLOCK) AS t
    USING (SELECT DISTINCT LookupId, Name FROM stg.Lookup WHERE Category = 'EventAttribute') AS s
        ON t.AttributeId = s.LookupId
    WHEN MATCHED AND EXISTS (SELECT s.Name EXCEPT SELECT t.Name) THEN
        UPDATE SET Name = s.Name
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (AttributeId, Name) VALUES (s.LookupId, s.Name);

    -- Each match is staged once, so the source has one row per MatchId.
    MERGE core.Match WITH (HOLDLOCK) AS t
    USING
    (
        SELECT MatchId, CompetitionId, SeasonId, MatchDate, KickOff, HomeTeamId, AwayTeamId,
               HomeScore, AwayScore, MatchWeek, CompetitionStage, StadiumName, RefereeName
        FROM stg.Match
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

    EXEC etl.ClearStagedDimensions;

    COMMIT TRANSACTION;
END;
GO

-- Replaces the facts of one staged match in a single transaction (ADR 0004), then clears its staging rows
-- and logs the load. Safe to run for several matches at once: it only writes rows of @MatchId, and it only
-- reads the dimensions, which nobody writes while facts load (ADR 0006).
-- Returns one row with the number of events, passes and shots inserted.
CREATE OR ALTER PROCEDURE etl.LoadMatchFacts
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

    IF NOT EXISTS (SELECT 1 FROM core.Match WHERE MatchId = @MatchId)
        THROW 50003, 'The match is not in core.Match. Run etl.LoadDimensions before loading its facts.', 1;

    IF NOT EXISTS (SELECT 1 FROM stg.Event WHERE MatchId = @MatchId)
        THROW 50001, 'The match has no staged events. Stage it before calling etl.LoadMatchFacts.', 1;

    BEGIN TRANSACTION;

    -- Children are deleted first and inserted last because of the foreign keys.
    --
    -- OPTION (LOOP JOIN) is about those foreign keys. SQL Server checks them with a join between the rows
    -- written and the other table, and chose a merge join over a full scan of core.Event, a plan compiled
    -- while the table was nearly empty. A scan reads, and waits for, the uncommitted rows of every other
    -- match being loaded, and each load held rows the others were scanning: deadlocks (ADR 0006). Nested
    -- loops check each row with a seek on its own key, so a load only ever reads rows of its own match.
    DELETE FROM core.LineupPosition  WHERE MatchId = @MatchId OPTION (LOOP JOIN);
    DELETE FROM core.Lineup          WHERE MatchId = @MatchId OPTION (LOOP JOIN);
    DELETE FROM core.EventRelated    WHERE MatchId = @MatchId OPTION (LOOP JOIN);
    DELETE FROM core.ShotFreezeFrame WHERE MatchId = @MatchId OPTION (LOOP JOIN);
    DELETE FROM core.Dribble         WHERE MatchId = @MatchId OPTION (LOOP JOIN);
    DELETE FROM core.Carry           WHERE MatchId = @MatchId OPTION (LOOP JOIN);
    DELETE FROM core.Shot            WHERE MatchId = @MatchId OPTION (LOOP JOIN);
    DELETE FROM core.Pass            WHERE MatchId = @MatchId OPTION (LOOP JOIN);
    DELETE FROM core.Event           WHERE MatchId = @MatchId OPTION (LOOP JOIN);

    INSERT INTO core.Event
        (MatchId, EventIndex, EventId, Period, TimestampMs, Minute, Second, EventTypeId, Possession,
         PossessionTeamId, PlayPatternId, TeamId, PlayerId, PositionId, LocationX, LocationY, Duration,
         IsUnderPressure, IsCounterpress, IsOffCamera, IsOut, ExtraJson)
    SELECT MatchId, EventIndex, EventId, Period, TimestampMs, Minute, Second, EventTypeId, Possession,
           PossessionTeamId, PlayPatternId, TeamId, PlayerId, PositionId, LocationX, LocationY, Duration,
           IsUnderPressure, IsCounterpress, IsOffCamera, IsOut, ExtraJson
    FROM stg.Event
    WHERE MatchId = @MatchId OPTION (LOOP JOIN);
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
    WHERE MatchId = @MatchId OPTION (LOOP JOIN);
    SET @PassRows = @@ROWCOUNT;

    INSERT INTO core.Shot
        (MatchId, EventIndex, StatsBombXg, EndX, EndY, EndZ, ShotTypeId, OutcomeId, TechniqueId, BodyPartId,
         KeyPassId, IsFirstTime, IsOneOnOne, IsOpenGoal, IsAerialWon, IsDeflected)
    SELECT MatchId, EventIndex, StatsBombXg, EndX, EndY, EndZ, ShotTypeId, OutcomeId, TechniqueId, BodyPartId,
           KeyPassId, IsFirstTime, IsOneOnOne, IsOpenGoal, IsAerialWon, IsDeflected
    FROM stg.Shot
    WHERE MatchId = @MatchId OPTION (LOOP JOIN);
    SET @ShotRows = @@ROWCOUNT;

    INSERT INTO core.ShotFreezeFrame (MatchId, EventIndex, Seq, PlayerId, PositionId, X, Y, IsTeammate)
    SELECT MatchId, EventIndex, Seq, PlayerId, PositionId, X, Y, IsTeammate
    FROM stg.ShotFreezeFrame
    WHERE MatchId = @MatchId OPTION (LOOP JOIN);

    INSERT INTO core.Carry (MatchId, EventIndex, EndX, EndY)
    SELECT MatchId, EventIndex, EndX, EndY
    FROM stg.Carry
    WHERE MatchId = @MatchId OPTION (LOOP JOIN);

    INSERT INTO core.Dribble (MatchId, EventIndex, OutcomeId, IsOverrun, IsNutmeg, IsNoTouch)
    SELECT MatchId, EventIndex, OutcomeId, IsOverrun, IsNutmeg, IsNoTouch
    FROM stg.Dribble
    WHERE MatchId = @MatchId OPTION (LOOP JOIN);

    INSERT INTO core.EventRelated (MatchId, EventIndex, RelatedEventIndex)
    SELECT MatchId, EventIndex, RelatedEventIndex
    FROM stg.EventRelated
    WHERE MatchId = @MatchId OPTION (LOOP JOIN);

    INSERT INTO core.Lineup (MatchId, PlayerId, TeamId, JerseyNumber)
    SELECT MatchId, PlayerId, TeamId, JerseyNumber
    FROM stg.Lineup
    WHERE MatchId = @MatchId OPTION (LOOP JOIN);

    INSERT INTO core.LineupPosition
        (MatchId, PlayerId, Seq, PositionId, FromSeconds, ToSeconds, FromPeriod, ToPeriod, StartReason, EndReason)
    SELECT MatchId, PlayerId, Seq, PositionId, FromSeconds, ToSeconds, FromPeriod, ToPeriod, StartReason, EndReason
    FROM stg.LineupPosition
    WHERE MatchId = @MatchId OPTION (LOOP JOIN);

    -- Bookkeeping, inside the same transaction so the log never claims a load that was rolled back.
    EXEC etl.ClearStagedMatch @MatchId = @MatchId;

    INSERT INTO etl.LoadLog (MatchId, FileSha256, Status, LoadedAtUtc, DurationMs, EventRows, PassRows, ShotRows)
    VALUES (@MatchId, @FileSha256, 'Succeeded', SYSUTCDATETIME(),
            @ClientElapsedMs + DATEDIFF(millisecond, @StartedAt, SYSUTCDATETIME()),
            @EventRows, @PassRows, @ShotRows);

    COMMIT TRANSACTION;

    SELECT @EventRows AS EventRows, @PassRows AS PassRows, @ShotRows AS ShotRows;
END;
GO
