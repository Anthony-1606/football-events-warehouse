-- Fact tables. Only primary keys and the EventId unique index for now: this is the
-- baseline that the Phase 3 indexing work is measured against.

-- Clustered on (MatchId, EventIndex): StatsBomb numbers events 1..n inside each match, so rows of a
-- match are written in key order (no page splits) and a whole match is one contiguous range to read
-- or to delete on reload. A random GUID clustered key would scatter every insert.
CREATE TABLE core.Event
(
    MatchId          int              NOT NULL,
    EventIndex       int              NOT NULL,
    EventId          uniqueidentifier NOT NULL,
    Period           tinyint          NOT NULL,
    TimestampMs      int              NOT NULL,  -- milliseconds since the start of the period
    Minute           tinyint          NOT NULL,
    Second           tinyint          NOT NULL,
    EventTypeId      tinyint          NOT NULL,
    Possession       smallint         NOT NULL,
    PossessionTeamId int              NOT NULL,
    PlayPatternId    tinyint          NOT NULL,
    TeamId           int              NOT NULL,
    PlayerId         int              NULL,
    PositionId       tinyint          NULL,
    LocationX        decimal(5, 2)    NULL,      -- pitch is 120 x 80
    LocationY        decimal(5, 2)    NULL,
    Duration         decimal(9, 6)    NULL,      -- seconds
    IsUnderPressure  bit              NOT NULL,
    IsCounterpress   bit              NOT NULL,
    IsOffCamera      bit              NOT NULL,
    IsOut            bit              NOT NULL,
    CONSTRAINT PK_Event PRIMARY KEY CLUSTERED (MatchId, EventIndex),
    CONSTRAINT FK_Event_Match FOREIGN KEY (MatchId) REFERENCES core.Match (MatchId),
    CONSTRAINT FK_Event_EventType FOREIGN KEY (EventTypeId) REFERENCES core.EventType (EventTypeId),
    CONSTRAINT FK_Event_PossessionTeam FOREIGN KEY (PossessionTeamId) REFERENCES core.Team (TeamId),
    CONSTRAINT FK_Event_PlayPattern FOREIGN KEY (PlayPatternId) REFERENCES core.PlayPattern (PlayPatternId),
    CONSTRAINT FK_Event_Team FOREIGN KEY (TeamId) REFERENCES core.Team (TeamId),
    CONSTRAINT FK_Event_Player FOREIGN KEY (PlayerId) REFERENCES core.Player (PlayerId),
    CONSTRAINT FK_Event_Position FOREIGN KEY (PositionId) REFERENCES core.Position (PositionId)
);

-- Other events point to an event by its GUID (related_events, key_pass_id, assisted_shot_id).
CREATE UNIQUE NONCLUSTERED INDEX UX_Event_EventId ON core.Event (EventId);

CREATE TABLE core.Pass
(
    MatchId            int              NOT NULL,
    EventIndex         int              NOT NULL,
    RecipientId        int              NULL,
    Length             decimal(5, 2)    NOT NULL,
    Angle              decimal(7, 6)    NOT NULL,  -- radians
    EndX               decimal(5, 2)    NOT NULL,
    EndY               decimal(5, 2)    NOT NULL,
    HeightId           smallint         NOT NULL,
    BodyPartId         smallint         NULL,
    PassTypeId         smallint         NULL,
    OutcomeId          smallint         NULL,      -- NULL means the pass was complete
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
    AssistedShotId     uniqueidentifier NULL,
    CONSTRAINT PK_Pass PRIMARY KEY CLUSTERED (MatchId, EventIndex),
    CONSTRAINT FK_Pass_Event FOREIGN KEY (MatchId, EventIndex) REFERENCES core.Event (MatchId, EventIndex),
    CONSTRAINT FK_Pass_Recipient FOREIGN KEY (RecipientId) REFERENCES core.Player (PlayerId),
    CONSTRAINT FK_Pass_Height FOREIGN KEY (HeightId) REFERENCES core.EventAttribute (AttributeId),
    CONSTRAINT FK_Pass_BodyPart FOREIGN KEY (BodyPartId) REFERENCES core.EventAttribute (AttributeId),
    CONSTRAINT FK_Pass_PassType FOREIGN KEY (PassTypeId) REFERENCES core.EventAttribute (AttributeId),
    CONSTRAINT FK_Pass_Outcome FOREIGN KEY (OutcomeId) REFERENCES core.EventAttribute (AttributeId),
    CONSTRAINT FK_Pass_Technique FOREIGN KEY (TechniqueId) REFERENCES core.EventAttribute (AttributeId)
);

CREATE TABLE core.Shot
(
    MatchId     int              NOT NULL,
    EventIndex  int              NOT NULL,
    StatsBombXg decimal(7, 6)    NOT NULL,
    EndX        decimal(5, 2)    NOT NULL,
    EndY        decimal(5, 2)    NOT NULL,
    EndZ        decimal(5, 2)    NULL,             -- height; StatsBomb omits it for some shots
    ShotTypeId  smallint         NOT NULL,
    OutcomeId   smallint         NOT NULL,
    TechniqueId smallint         NOT NULL,
    BodyPartId  smallint         NOT NULL,
    KeyPassId   uniqueidentifier NULL,
    IsFirstTime bit              NOT NULL,
    IsOneOnOne  bit              NOT NULL,
    IsOpenGoal  bit              NOT NULL,
    IsAerialWon bit              NOT NULL,
    IsDeflected bit              NOT NULL,
    CONSTRAINT PK_Shot PRIMARY KEY CLUSTERED (MatchId, EventIndex),
    CONSTRAINT FK_Shot_Event FOREIGN KEY (MatchId, EventIndex) REFERENCES core.Event (MatchId, EventIndex),
    CONSTRAINT FK_Shot_ShotType FOREIGN KEY (ShotTypeId) REFERENCES core.EventAttribute (AttributeId),
    CONSTRAINT FK_Shot_Outcome FOREIGN KEY (OutcomeId) REFERENCES core.EventAttribute (AttributeId),
    CONSTRAINT FK_Shot_Technique FOREIGN KEY (TechniqueId) REFERENCES core.EventAttribute (AttributeId),
    CONSTRAINT FK_Shot_BodyPart FOREIGN KEY (BodyPartId) REFERENCES core.EventAttribute (AttributeId)
);
