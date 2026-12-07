-- Staging: a flat copy of what .NET read from the JSON, filled with SqlBulkCopy.
-- Heaps with no constraints, so bulk inserts are as cheap as possible; etl.LoadMatch validates the data
-- when it moves it to core. Every table carries MatchId, so the rows of one match can be staged,
-- loaded and cleared without touching the rows of another.

CREATE TABLE stg.Match
(
    MatchId                int           NOT NULL,
    CompetitionId          int           NOT NULL,
    CompetitionName        nvarchar(100) NOT NULL,
    CompetitionCountryName nvarchar(100) NOT NULL,
    SeasonId               int           NOT NULL,
    SeasonName             nvarchar(20)  NOT NULL,
    MatchDate              date          NOT NULL,
    KickOff                time(3)       NULL,
    HomeTeamId             int           NOT NULL,
    AwayTeamId             int           NOT NULL,
    HomeScore              tinyint       NOT NULL,
    AwayScore              tinyint       NOT NULL,
    MatchWeek              tinyint       NULL,
    CompetitionStage       nvarchar(50)  NULL,
    StadiumName            nvarchar(100) NULL,
    RefereeName            nvarchar(100) NULL
);

CREATE TABLE stg.Team
(
    MatchId     int           NOT NULL,
    TeamId      int           NOT NULL,
    Name        nvarchar(100) NOT NULL,
    CountryName nvarchar(100) NULL
);

CREATE TABLE stg.Player
(
    MatchId     int           NOT NULL,
    PlayerId    int           NOT NULL,
    Name        nvarchar(100) NOT NULL,
    Nickname    nvarchar(100) NULL,
    CountryName nvarchar(100) NULL
);

-- All catalogs in one table; Category names the core table each row goes to.
CREATE TABLE stg.Lookup
(
    MatchId  int          NOT NULL,
    Category varchar(20)  NOT NULL,
    LookupId smallint     NOT NULL,
    Name     nvarchar(50) NOT NULL
);

CREATE TABLE stg.Event
(
    MatchId          int              NOT NULL,
    EventIndex       int              NOT NULL,
    EventId          uniqueidentifier NOT NULL,
    Period           tinyint          NOT NULL,
    TimestampMs      int              NOT NULL,
    Minute           tinyint          NOT NULL,
    Second           tinyint          NOT NULL,
    EventTypeId      tinyint          NOT NULL,
    Possession       smallint         NOT NULL,
    PossessionTeamId int              NOT NULL,
    PlayPatternId    tinyint          NOT NULL,
    TeamId           int              NOT NULL,
    PlayerId         int              NULL,
    PositionId       tinyint          NULL,
    LocationX        decimal(5, 2)    NULL,
    LocationY        decimal(5, 2)    NULL,
    Duration         decimal(9, 6)    NULL,
    IsUnderPressure  bit              NOT NULL,
    IsCounterpress   bit              NOT NULL,
    IsOffCamera      bit              NOT NULL,
    IsOut            bit              NOT NULL
);

CREATE TABLE stg.Pass
(
    MatchId            int              NOT NULL,
    EventIndex         int              NOT NULL,
    RecipientId        int              NULL,
    Length             decimal(5, 2)    NOT NULL,
    Angle              decimal(7, 6)    NOT NULL,
    EndX               decimal(5, 2)    NOT NULL,
    EndY               decimal(5, 2)    NOT NULL,
    HeightId           smallint         NOT NULL,
    BodyPartId         smallint         NULL,
    PassTypeId         smallint         NULL,
    OutcomeId          smallint         NULL,
    TechniqueId        smallint         NULL,
    IsComplete         bit              NOT NULL,
    IsCross            bit              NOT NULL,
    IsSwitch           bit              NOT NULL,
    IsCutBack          bit              NOT NULL,
    IsShotAssist       bit              NOT NULL,
    IsGoalAssist       bit              NOT NULL,
    IsThroughBall      bit              NOT NULL,
    IsAerialWon        bit              NOT NULL,
    IsInswinging       bit              NOT NULL,
    IsOutswinging      bit              NOT NULL,
    IsNoTouch          bit              NOT NULL,
    IsDeflected        bit              NOT NULL,
    IsMiscommunication bit              NOT NULL,
    AssistedShotId     uniqueidentifier NULL
);

CREATE TABLE stg.Shot
(
    MatchId     int              NOT NULL,
    EventIndex  int              NOT NULL,
    StatsBombXg decimal(7, 6)    NOT NULL,
    EndX        decimal(5, 2)    NOT NULL,
    EndY        decimal(5, 2)    NOT NULL,
    EndZ        decimal(5, 2)    NULL,
    ShotTypeId  smallint         NOT NULL,
    OutcomeId   smallint         NOT NULL,
    TechniqueId smallint         NOT NULL,
    BodyPartId  smallint         NOT NULL,
    KeyPassId   uniqueidentifier NULL,
    IsFirstTime bit              NOT NULL,
    IsOneOnOne  bit              NOT NULL,
    IsOpenGoal  bit              NOT NULL,
    IsAerialWon bit              NOT NULL,
    IsDeflected bit              NOT NULL
);

-- One row per load attempt. The latest successful row of a match holds the file hash
-- used to skip a match whose files have not changed (ADR 0004).
CREATE TABLE etl.LoadLog
(
    LoadId       int IDENTITY(1, 1) NOT NULL,
    MatchId      int                NOT NULL,
    FileSha256   binary(32)         NOT NULL,
    Status       varchar(10)        NOT NULL,
    LoadedAtUtc  datetime2(3)       NOT NULL,
    DurationMs   int                NOT NULL,
    EventRows    int                NULL,
    PassRows     int                NULL,
    ShotRows     int                NULL,
    ErrorMessage nvarchar(2000)     NULL,
    CONSTRAINT PK_LoadLog PRIMARY KEY CLUSTERED (LoadId),
    CONSTRAINT CK_LoadLog_Status CHECK (Status IN ('Succeeded', 'Failed'))
);

-- Serves "latest successful hash of this match": the clustered key LoadId is appended to the index
-- keys, so the newest row is the last entry of each (MatchId, Status) range.
CREATE NONCLUSTERED INDEX IX_LoadLog_MatchId_Status ON etl.LoadLog (MatchId, Status) INCLUDE (FileSha256);
