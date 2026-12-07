-- Dimensions and catalogs of the core model. Ids are StatsBomb's own ids (natural keys), so every
-- load of any match agrees on them without a lookup step.

CREATE TABLE core.Competition
(
    CompetitionId int           NOT NULL,
    Name          nvarchar(100) NOT NULL,
    CountryName   nvarchar(100) NOT NULL,
    CONSTRAINT PK_Competition PRIMARY KEY CLUSTERED (CompetitionId)
);

-- StatsBomb shares season ids across competitions (27 = 2015/2016 in La Liga, Premier League and
-- Champions League), so a season stands on its own and CompetitionSeason links the two.
CREATE TABLE core.Season
(
    SeasonId int          NOT NULL,
    Name     nvarchar(20) NOT NULL,
    CONSTRAINT PK_Season PRIMARY KEY CLUSTERED (SeasonId)
);

CREATE TABLE core.CompetitionSeason
(
    CompetitionId int NOT NULL,
    SeasonId      int NOT NULL,
    CONSTRAINT PK_CompetitionSeason PRIMARY KEY CLUSTERED (CompetitionId, SeasonId),
    CONSTRAINT FK_CompetitionSeason_Competition FOREIGN KEY (CompetitionId) REFERENCES core.Competition (CompetitionId),
    CONSTRAINT FK_CompetitionSeason_Season FOREIGN KEY (SeasonId) REFERENCES core.Season (SeasonId)
);

CREATE TABLE core.Team
(
    TeamId      int           NOT NULL,
    Name        nvarchar(100) NOT NULL,
    CountryName nvarchar(100) NULL,
    CONSTRAINT PK_Team PRIMARY KEY CLUSTERED (TeamId)
);

CREATE TABLE core.Player
(
    PlayerId    int           NOT NULL,
    Name        nvarchar(100) NOT NULL,
    Nickname    nvarchar(100) NULL,
    CountryName nvarchar(100) NULL,
    CONSTRAINT PK_Player PRIMARY KEY CLUSTERED (PlayerId)
);

-- Catalogs (ADR 0003). Event types, play patterns and positions reuse each other's ids,
-- so each gets its own table. Pass and shot details share one id space, so they share one table.
CREATE TABLE core.EventType
(
    EventTypeId tinyint      NOT NULL,
    Name        nvarchar(50) NOT NULL,
    CONSTRAINT PK_EventType PRIMARY KEY CLUSTERED (EventTypeId)
);

CREATE TABLE core.PlayPattern
(
    PlayPatternId tinyint      NOT NULL,
    Name          nvarchar(50) NOT NULL,
    CONSTRAINT PK_PlayPattern PRIMARY KEY CLUSTERED (PlayPatternId)
);

CREATE TABLE core.Position
(
    PositionId tinyint      NOT NULL,
    Name       nvarchar(50) NOT NULL,
    CONSTRAINT PK_Position PRIMARY KEY CLUSTERED (PositionId)
);

CREATE TABLE core.EventAttribute
(
    AttributeId smallint     NOT NULL,
    Name        nvarchar(50) NOT NULL,
    CONSTRAINT PK_EventAttribute PRIMARY KEY CLUSTERED (AttributeId)
);

CREATE TABLE core.Match
(
    MatchId          int           NOT NULL,
    CompetitionId    int           NOT NULL,
    SeasonId         int           NOT NULL,
    MatchDate        date          NOT NULL,
    KickOff          time(3)       NULL,
    HomeTeamId       int           NOT NULL,
    AwayTeamId       int           NOT NULL,
    HomeScore        tinyint       NOT NULL,
    AwayScore        tinyint       NOT NULL,
    MatchWeek        tinyint       NULL,
    CompetitionStage nvarchar(50)  NULL,
    StadiumName      nvarchar(100) NULL,
    RefereeName      nvarchar(100) NULL,
    CONSTRAINT PK_Match PRIMARY KEY CLUSTERED (MatchId),
    CONSTRAINT FK_Match_CompetitionSeason FOREIGN KEY (CompetitionId, SeasonId)
        REFERENCES core.CompetitionSeason (CompetitionId, SeasonId),
    CONSTRAINT FK_Match_HomeTeam FOREIGN KEY (HomeTeamId) REFERENCES core.Team (TeamId),
    CONSTRAINT FK_Match_AwayTeam FOREIGN KEY (AwayTeamId) REFERENCES core.Team (TeamId)
);
