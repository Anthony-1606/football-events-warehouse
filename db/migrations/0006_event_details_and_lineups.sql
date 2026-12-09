-- Phase 2: event details with their own table (carry, dribble, freeze frames), links between events,
-- lineups, and core.Event.ExtraJson for every other event detail (ADR 0005).

-- Native json type (SQL Server 2025): validated on insert and stored in a binary format that JSON_VALUE
-- reads without parsing text. Holds duel, goalkeeper, tactics and the other details without a table.
ALTER TABLE core.Event ADD ExtraJson json NULL;

-- Phase 1 sized Duration from one match. Across the full dataset it ranges from -2660.414 (match 3754232)
-- to 1746.5853 seconds: four integer digits, one more than decimal(9, 6) holds.
ALTER TABLE core.Event ALTER COLUMN Duration decimal(10, 6) NULL;

-- Like the other details, keyed by the event it belongs to.
CREATE TABLE core.Carry
(
    MatchId    int           NOT NULL,
    EventIndex int           NOT NULL,
    EndX       decimal(5, 2) NOT NULL,  -- the start is core.Event.LocationX/Y
    EndY       decimal(5, 2) NOT NULL,
    CONSTRAINT PK_Carry PRIMARY KEY CLUSTERED (MatchId, EventIndex),
    CONSTRAINT FK_Carry_Event FOREIGN KEY (MatchId, EventIndex) REFERENCES core.Event (MatchId, EventIndex)
);

CREATE TABLE core.Dribble
(
    MatchId    int      NOT NULL,
    EventIndex int      NOT NULL,
    OutcomeId  smallint NOT NULL,
    IsOverrun  bit      NOT NULL,
    IsNutmeg   bit      NOT NULL,
    IsNoTouch  bit      NOT NULL,
    CONSTRAINT PK_Dribble PRIMARY KEY CLUSTERED (MatchId, EventIndex),
    CONSTRAINT FK_Dribble_Event FOREIGN KEY (MatchId, EventIndex) REFERENCES core.Event (MatchId, EventIndex),
    CONSTRAINT FK_Dribble_Outcome FOREIGN KEY (OutcomeId) REFERENCES core.EventAttribute (AttributeId)
);

-- Where the other players stood when the shot was taken. Seq keeps the order of the JSON array.
CREATE TABLE core.ShotFreezeFrame
(
    MatchId    int           NOT NULL,
    EventIndex int           NOT NULL,
    Seq        tinyint       NOT NULL,
    PlayerId   int           NOT NULL,
    PositionId tinyint       NOT NULL,
    X          decimal(5, 2) NOT NULL,
    Y          decimal(5, 2) NOT NULL,
    IsTeammate bit           NOT NULL,
    CONSTRAINT PK_ShotFreezeFrame PRIMARY KEY CLUSTERED (MatchId, EventIndex, Seq),
    CONSTRAINT FK_ShotFreezeFrame_Shot FOREIGN KEY (MatchId, EventIndex) REFERENCES core.Shot (MatchId, EventIndex),
    CONSTRAINT FK_ShotFreezeFrame_Player FOREIGN KEY (PlayerId) REFERENCES core.Player (PlayerId),
    CONSTRAINT FK_ShotFreezeFrame_Position FOREIGN KEY (PositionId) REFERENCES core.Position (PositionId)
);

-- related_events, with the GUID resolved to the related event's index in the same match: both ends join on
-- the clustered key, and each row takes 12 bytes instead of 24.
CREATE TABLE core.EventRelated
(
    MatchId           int NOT NULL,
    EventIndex        int NOT NULL,
    RelatedEventIndex int NOT NULL,
    CONSTRAINT PK_EventRelated PRIMARY KEY CLUSTERED (MatchId, EventIndex, RelatedEventIndex),
    CONSTRAINT FK_EventRelated_Event FOREIGN KEY (MatchId, EventIndex) REFERENCES core.Event (MatchId, EventIndex),
    CONSTRAINT FK_EventRelated_RelatedEvent FOREIGN KEY (MatchId, RelatedEventIndex) REFERENCES core.Event (MatchId, EventIndex)
);

-- The second foreign key needs an index of its own. Deleting a match's events (a reload) checks that no row
-- here still points at them; with only the primary key to search, each check read every related row of the
-- match, or the whole table, and waited for the rows other parallel loads were writing (ADR 0006).
CREATE NONCLUSTERED INDEX IX_EventRelated_RelatedEvent ON core.EventRelated (MatchId, RelatedEventIndex);

-- Every player in a team's squad for the match, including substitutes who never came on.
CREATE TABLE core.Lineup
(
    MatchId      int     NOT NULL,
    PlayerId     int     NOT NULL,
    TeamId       int     NOT NULL,
    JerseyNumber tinyint NOT NULL,
    CONSTRAINT PK_Lineup PRIMARY KEY CLUSTERED (MatchId, PlayerId),
    CONSTRAINT FK_Lineup_Match FOREIGN KEY (MatchId) REFERENCES core.Match (MatchId),
    CONSTRAINT FK_Lineup_Team FOREIGN KEY (TeamId) REFERENCES core.Team (TeamId),
    CONSTRAINT FK_Lineup_Player FOREIGN KEY (PlayerId) REFERENCES core.Player (PlayerId)
);

-- Each spell of a player in one position. Times are the match clock in seconds (minute * 60 + second);
-- ToSeconds and ToPeriod are NULL when the player stayed in the position until the final whistle.
CREATE TABLE core.LineupPosition
(
    MatchId     int          NOT NULL,
    PlayerId    int          NOT NULL,
    Seq         tinyint      NOT NULL,
    PositionId  tinyint      NOT NULL,
    FromSeconds int          NOT NULL,
    ToSeconds   int          NULL,
    FromPeriod  tinyint      NOT NULL,
    ToPeriod    tinyint      NULL,
    StartReason nvarchar(50) NOT NULL,
    EndReason   nvarchar(50) NOT NULL,
    CONSTRAINT PK_LineupPosition PRIMARY KEY CLUSTERED (MatchId, PlayerId, Seq),
    CONSTRAINT FK_LineupPosition_Lineup FOREIGN KEY (MatchId, PlayerId) REFERENCES core.Lineup (MatchId, PlayerId),
    CONSTRAINT FK_LineupPosition_Position FOREIGN KEY (PositionId) REFERENCES core.Position (PositionId)
);

-- Staging mirrors of the new tables.
ALTER TABLE stg.Event ADD ExtraJson json NULL;
ALTER TABLE stg.Event ALTER COLUMN Duration decimal(10, 6) NULL;

CREATE TABLE stg.Carry
(
    MatchId    int           NOT NULL,
    EventIndex int           NOT NULL,
    EndX       decimal(5, 2) NOT NULL,
    EndY       decimal(5, 2) NOT NULL
);

CREATE TABLE stg.Dribble
(
    MatchId    int      NOT NULL,
    EventIndex int      NOT NULL,
    OutcomeId  smallint NOT NULL,
    IsOverrun  bit      NOT NULL,
    IsNutmeg   bit      NOT NULL,
    IsNoTouch  bit      NOT NULL
);

CREATE TABLE stg.ShotFreezeFrame
(
    MatchId    int           NOT NULL,
    EventIndex int           NOT NULL,
    Seq        tinyint       NOT NULL,
    PlayerId   int           NOT NULL,
    PositionId tinyint       NOT NULL,
    X          decimal(5, 2) NOT NULL,
    Y          decimal(5, 2) NOT NULL,
    IsTeammate bit           NOT NULL
);

CREATE TABLE stg.EventRelated
(
    MatchId           int NOT NULL,
    EventIndex        int NOT NULL,
    RelatedEventIndex int NOT NULL
);

CREATE TABLE stg.Lineup
(
    MatchId      int     NOT NULL,
    PlayerId     int     NOT NULL,
    TeamId       int     NOT NULL,
    JerseyNumber tinyint NOT NULL
);

CREATE TABLE stg.LineupPosition
(
    MatchId     int          NOT NULL,
    PlayerId    int          NOT NULL,
    Seq         tinyint      NOT NULL,
    PositionId  tinyint      NOT NULL,
    FromSeconds int          NOT NULL,
    ToSeconds   int          NULL,
    FromPeriod  tinyint      NOT NULL,
    ToPeriod    tinyint      NULL,
    StartReason nvarchar(50) NOT NULL,
    EndReason   nvarchar(50) NOT NULL
);

-- Matches now load in parallel (ADR 0006). On a heap, "DELETE ... WHERE MatchId = @MatchId" scans every row,
-- so a load would read, and wait for, rows that another load is writing. Clustering the fact staging tables
-- on MatchId makes each load seek to its own rows only. The dimension staging tables stay heaps: only the
-- single-threaded pre-pass uses them.
CREATE CLUSTERED INDEX CX_Event           ON stg.Event (MatchId);
CREATE CLUSTERED INDEX CX_Pass            ON stg.Pass (MatchId);
CREATE CLUSTERED INDEX CX_Shot            ON stg.Shot (MatchId);
CREATE CLUSTERED INDEX CX_ShotFreezeFrame ON stg.ShotFreezeFrame (MatchId);
CREATE CLUSTERED INDEX CX_Carry           ON stg.Carry (MatchId);
CREATE CLUSTERED INDEX CX_Dribble         ON stg.Dribble (MatchId);
CREATE CLUSTERED INDEX CX_EventRelated    ON stg.EventRelated (MatchId);
CREATE CLUSTERED INDEX CX_Lineup          ON stg.Lineup (MatchId);
CREATE CLUSTERED INDEX CX_LineupPosition  ON stg.LineupPosition (MatchId);

-- Parallel loads write different matches, so they never share a row, but neighbouring MatchIds share pages.
-- Row locks only, on every table a load writes, so that whatever one load locks never covers rows of
-- another (ADR 0006). The cost: ALTER INDEX ... REORGANIZE needs page locks; use REBUILD instead.
ALTER INDEX PK_Event           ON core.Event           SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX UX_Event_EventId   ON core.Event           SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX PK_Pass            ON core.Pass            SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX PK_Shot            ON core.Shot            SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX PK_ShotFreezeFrame ON core.ShotFreezeFrame SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX PK_Carry           ON core.Carry           SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX PK_Dribble         ON core.Dribble         SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX PK_EventRelated    ON core.EventRelated    SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX IX_EventRelated_RelatedEvent ON core.EventRelated SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX PK_Lineup          ON core.Lineup          SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX PK_LineupPosition  ON core.LineupPosition  SET (ALLOW_PAGE_LOCKS = OFF);

ALTER INDEX CX_Event           ON stg.Event            SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX CX_Pass            ON stg.Pass             SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX CX_Shot            ON stg.Shot             SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX CX_ShotFreezeFrame ON stg.ShotFreezeFrame  SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX CX_Carry           ON stg.Carry            SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX CX_Dribble         ON stg.Dribble          SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX CX_EventRelated    ON stg.EventRelated     SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX CX_Lineup          ON stg.Lineup           SET (ALLOW_PAGE_LOCKS = OFF);
ALTER INDEX CX_LineupPosition  ON stg.LineupPosition   SET (ALLOW_PAGE_LOCKS = OFF);
