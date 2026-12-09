-- Table types for the "tvp" strategy of bench-load (docs/performance.md, "Load strategies"). The load itself
-- uses SqlBulkCopy and never needs them. One type per stg table, with the same columns in the same order:
-- a DataTable is matched to a table type by column position.
-- ExtraJson is nvarchar(max) here; the INSERT into stg.Event converts it to json.

CREATE TYPE stg.MatchRows AS TABLE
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

CREATE TYPE stg.TeamRows AS TABLE
(
    MatchId     int           NOT NULL,
    TeamId      int           NOT NULL,
    Name        nvarchar(100) NOT NULL,
    CountryName nvarchar(100) NULL
);

CREATE TYPE stg.PlayerRows AS TABLE
(
    MatchId     int           NOT NULL,
    PlayerId    int           NOT NULL,
    Name        nvarchar(100) NOT NULL,
    Nickname    nvarchar(100) NULL,
    CountryName nvarchar(100) NULL
);

CREATE TYPE stg.LookupRows AS TABLE
(
    MatchId  int          NOT NULL,
    Category varchar(20)  NOT NULL,
    LookupId smallint     NOT NULL,
    Name     nvarchar(50) NOT NULL
);

CREATE TYPE stg.EventRows AS TABLE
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
    Duration         decimal(10, 6)   NULL,
    IsUnderPressure  bit              NOT NULL,
    IsCounterpress   bit              NOT NULL,
    IsOffCamera      bit              NOT NULL,
    IsOut            bit              NOT NULL,
    ExtraJson        nvarchar(max)    NULL
);

CREATE TYPE stg.PassRows AS TABLE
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

CREATE TYPE stg.ShotRows AS TABLE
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

CREATE TYPE stg.ShotFreezeFrameRows AS TABLE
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

CREATE TYPE stg.CarryRows AS TABLE
(
    MatchId    int           NOT NULL,
    EventIndex int           NOT NULL,
    EndX       decimal(5, 2) NOT NULL,
    EndY       decimal(5, 2) NOT NULL
);

CREATE TYPE stg.DribbleRows AS TABLE
(
    MatchId    int      NOT NULL,
    EventIndex int      NOT NULL,
    OutcomeId  smallint NOT NULL,
    IsOverrun  bit      NOT NULL,
    IsNutmeg   bit      NOT NULL,
    IsNoTouch  bit      NOT NULL
);

CREATE TYPE stg.EventRelatedRows AS TABLE
(
    MatchId           int NOT NULL,
    EventIndex        int NOT NULL,
    RelatedEventIndex int NOT NULL
);

CREATE TYPE stg.LineupRows AS TABLE
(
    MatchId      int     NOT NULL,
    PlayerId     int     NOT NULL,
    TeamId       int     NOT NULL,
    JerseyNumber tinyint NOT NULL
);

CREATE TYPE stg.LineupPositionRows AS TABLE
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
