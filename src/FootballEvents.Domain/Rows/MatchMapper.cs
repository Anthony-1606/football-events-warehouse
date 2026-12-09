using System.Text.Json;
using FootballEvents.Domain.StatsBomb;

namespace FootballEvents.Domain.Rows;

/// <summary>
/// Turns the StatsBomb files of one match into flat rows. Pure: no I/O, so every rule is unit tested.
/// </summary>
/// <remarks>
/// The two methods must agree: every player, position and catalog id that <see cref="MapFacts"/> points to
/// must be produced by <see cref="MapDimensions"/>, or the foreign keys reject the load.
/// </remarks>
public static class MatchMapper
{
    /// <summary>
    /// The match row and the members it shares with other matches: teams, players and catalog entries.
    /// </summary>
    public static DimensionRows MapDimensions(MatchDto match, IReadOnlyList<EventDto> events, IReadOnlyList<LineupTeamDto> lineups)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(lineups);

        return new DimensionRows(MapMatch(match), MapTeams(match), MapPlayers(events, lineups), MapLookups(events, lineups));
    }

    /// <summary>
    /// The rows owned by this match: events, their details, the links between events, and the lineups.
    /// </summary>
    /// <exception cref="InvalidDataException">An event points to a related event that is not in the match.</exception>
    public static FactRows MapFacts(int matchId, IReadOnlyList<EventDto> events, IReadOnlyList<LineupTeamDto> lineups)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(lineups);

        var eventRows = new List<EventRow>(events.Count);
        var passRows = new List<PassRow>();
        var shotRows = new List<ShotRow>();
        var freezeFrameRows = new List<ShotFreezeFrameRow>();
        var carryRows = new List<CarryRow>();
        var dribbleRows = new List<DribbleRow>();
        var relatedRows = new List<EventRelatedRow>();

        var indexById = events.ToDictionary(e => e.Id, e => e.Index);

        foreach (var e in events)
        {
            eventRows.Add(MapEvent(matchId, e));

            if (e.Pass is { } pass)
            {
                passRows.Add(MapPass(matchId, e.Index, pass));
            }

            if (e.Shot is { } shot)
            {
                shotRows.Add(MapShot(matchId, e.Index, shot));
                freezeFrameRows.AddRange(MapFreezeFrame(matchId, e.Index, shot));
            }

            if (e.Carry is { } carry)
            {
                var end = PitchPoint.Parse(carry.EndLocation);
                carryRows.Add(new CarryRow(matchId, e.Index, end.X, end.Y));
            }

            if (e.Dribble is { } dribble)
            {
                dribbleRows.Add(new DribbleRow(
                    matchId, e.Index, checked((short)dribble.Outcome.Id), dribble.Overrun, dribble.Nutmeg, dribble.NoTouch));
            }

            foreach (var relatedId in e.RelatedEvents)
            {
                if (!indexById.TryGetValue(relatedId, out var relatedIndex))
                {
                    throw new InvalidDataException(
                        $"Event {e.Index} of match {matchId} has related event {relatedId}, which is not in the match.");
                }

                relatedRows.Add(new EventRelatedRow(matchId, e.Index, relatedIndex));
            }
        }

        var lineupRows = new List<LineupRow>();
        var positionRows = new List<LineupPositionRow>();
        foreach (var team in lineups)
        {
            foreach (var player in team.Lineup)
            {
                lineupRows.Add(new LineupRow(matchId, player.PlayerId, team.TeamId, player.JerseyNumber));
                positionRows.AddRange(player.Positions.Select((position, i) => MapLineupPosition(matchId, player.PlayerId, i, position)));
            }
        }

        return new FactRows(
            matchId, eventRows, passRows, shotRows, freezeFrameRows, carryRows, dribbleRows, relatedRows, lineupRows, positionRows);
    }

    private static MatchRow MapMatch(MatchDto match) => new()
    {
        MatchId = match.MatchId,
        CompetitionId = match.Competition.CompetitionId,
        CompetitionName = match.Competition.CompetitionName,
        CompetitionCountryName = match.Competition.CountryName,
        SeasonId = match.Season.SeasonId,
        SeasonName = match.Season.SeasonName,
        MatchDate = match.MatchDate,
        KickOff = match.KickOff,
        HomeTeamId = match.HomeTeam.HomeTeamId,
        AwayTeamId = match.AwayTeam.AwayTeamId,
        HomeScore = match.HomeScore,
        AwayScore = match.AwayScore,
        MatchWeek = match.MatchWeek,
        CompetitionStage = match.CompetitionStage?.Name,
        StadiumName = match.Stadium?.Name,
        RefereeName = match.Referee?.Name,
    };

    private static List<TeamRow> MapTeams(MatchDto match) =>
    [
        new TeamRow(match.HomeTeam.HomeTeamId, match.HomeTeam.HomeTeamName, match.HomeTeam.Country?.Name),
        new TeamRow(match.AwayTeam.AwayTeamId, match.AwayTeam.AwayTeamName, match.AwayTeam.Country?.Name),
    ];

    private static List<PlayerRow> MapPlayers(IReadOnlyList<EventDto> events, IReadOnlyList<LineupTeamDto> lineups)
    {
        // The lineup is the richer source (nickname, country), so it goes first.
        var players = new Dictionary<int, PlayerRow>();
        foreach (var player in lineups.SelectMany(team => team.Lineup))
        {
            players[player.PlayerId] = new PlayerRow(
                player.PlayerId, player.PlayerName, player.PlayerNickname, player.Country?.Name);
        }

        // Every player an event points to must exist, or the foreign keys would reject the load.
        foreach (var e in events)
        {
            AddIfMissing(e.Player);
            AddIfMissing(e.Pass?.Recipient);
            foreach (var frame in e.Shot?.FreezeFrame ?? [])
            {
                AddIfMissing(frame.Player);
            }
        }

        return [.. players.Values];

        void AddIfMissing(IdName? player)
        {
            if (player is not null)
            {
                players.TryAdd(player.Id, new PlayerRow(player.Id, player.Name, Nickname: null, CountryName: null));
            }
        }
    }

    private static List<LookupRow> MapLookups(IReadOnlyList<EventDto> events, IReadOnlyList<LineupTeamDto> lineups)
    {
        // Duplicates are removed only when category, id and name all match. If StatsBomb ever gives one id
        // two names, both rows survive and etl.LoadDimensions rejects the load instead of silently picking one.
        var lookups = new HashSet<LookupRow>();

        foreach (var e in events)
        {
            Add(LookupCategory.EventType, e.Type);
            Add(LookupCategory.PlayPattern, e.PlayPattern);
            Add(LookupCategory.Position, e.Position);

            if (e.Pass is { } pass)
            {
                Add(LookupCategory.EventAttribute, pass.Height);
                Add(LookupCategory.EventAttribute, pass.BodyPart);
                Add(LookupCategory.EventAttribute, pass.Type);
                Add(LookupCategory.EventAttribute, pass.Outcome);
                Add(LookupCategory.EventAttribute, pass.Technique);
            }

            if (e.Shot is { } shot)
            {
                Add(LookupCategory.EventAttribute, shot.Type);
                Add(LookupCategory.EventAttribute, shot.Outcome);
                Add(LookupCategory.EventAttribute, shot.Technique);
                Add(LookupCategory.EventAttribute, shot.BodyPart);
                foreach (var frame in shot.FreezeFrame ?? [])
                {
                    Add(LookupCategory.Position, frame.Position);
                }
            }

            Add(LookupCategory.EventAttribute, e.Dribble?.Outcome);
        }

        foreach (var position in lineups.SelectMany(team => team.Lineup).SelectMany(player => player.Positions))
        {
            lookups.Add(new LookupRow(LookupCategory.Position, position.PositionId, position.Position));
        }

        return [.. lookups];

        void Add(string category, IdName? item)
        {
            if (item is not null)
            {
                lookups.Add(new LookupRow(category, item.Id, item.Name));
            }
        }
    }

    private static EventRow MapEvent(int matchId, EventDto e)
    {
        var location = PitchPoint.ParseOptional(e.Location);

        return new EventRow
        {
            MatchId = matchId,
            EventIndex = e.Index,
            EventId = e.Id,
            Period = e.Period,
            TimestampMs = EventTimestamp.ToMilliseconds(e.Timestamp),
            Minute = e.Minute,
            Second = e.Second,
            // checked: an id that does not fit the tinyint column must fail, not wrap around.
            EventTypeId = checked((byte)e.Type.Id),
            Possession = e.Possession,
            PossessionTeamId = e.PossessionTeam.Id,
            PlayPatternId = checked((byte)e.PlayPattern.Id),
            TeamId = e.Team.Id,
            PlayerId = e.Player?.Id,
            PositionId = e.Position is null ? null : checked((byte)e.Position.Id),
            LocationX = location?.X,
            LocationY = location?.Y,
            Duration = e.Duration is { } duration ? Round(duration, 6) : null,
            IsUnderPressure = e.UnderPressure,
            IsCounterpress = e.Counterpress,
            IsOffCamera = e.OffCamera,
            IsOut = e.Out,
            ExtraJson = e.Extra is { Count: > 0 } extra ? JsonSerializer.Serialize(extra, StatsBombJson.WriteOptions) : null,
        };
    }

    private static PassRow MapPass(int matchId, int eventIndex, PassDto pass)
    {
        var end = PitchPoint.Parse(pass.EndLocation);

        return new PassRow
        {
            MatchId = matchId,
            EventIndex = eventIndex,
            RecipientId = pass.Recipient?.Id,
            Length = Round(pass.Length, 2),
            Angle = Round(pass.Angle, 6),
            EndX = end.X,
            EndY = end.Y,
            HeightId = checked((short)pass.Height.Id),
            BodyPartId = AttributeId(pass.BodyPart),
            PassTypeId = AttributeId(pass.Type),
            OutcomeId = AttributeId(pass.Outcome),
            TechniqueId = AttributeId(pass.Technique),
            // StatsBomb omits pass.outcome when the pass is complete.
            IsComplete = pass.Outcome is null,
            IsCross = pass.Cross,
            IsSwitch = pass.Switch,
            IsCutBack = pass.CutBack,
            IsShotAssist = pass.ShotAssist,
            IsGoalAssist = pass.GoalAssist,
            IsThroughBall = pass.ThroughBall,
            IsAerialWon = pass.AerialWon,
            IsInswinging = pass.Inswinging,
            IsOutswinging = pass.Outswinging,
            IsNoTouch = pass.NoTouch,
            IsDeflected = pass.Deflected,
            IsMiscommunication = pass.Miscommunication,
            AssistedShotId = pass.AssistedShotId,
        };
    }

    private static ShotRow MapShot(int matchId, int eventIndex, ShotDto shot)
    {
        var end = PitchPoint.Parse(shot.EndLocation);

        return new ShotRow
        {
            MatchId = matchId,
            EventIndex = eventIndex,
            StatsBombXg = Round(shot.StatsbombXg, 6),
            EndX = end.X,
            EndY = end.Y,
            EndZ = end.Z,
            ShotTypeId = checked((short)shot.Type.Id),
            OutcomeId = checked((short)shot.Outcome.Id),
            TechniqueId = checked((short)shot.Technique.Id),
            BodyPartId = checked((short)shot.BodyPart.Id),
            KeyPassId = shot.KeyPassId,
            IsFirstTime = shot.FirstTime,
            IsOneOnOne = shot.OneOnOne,
            IsOpenGoal = shot.OpenGoal,
            IsAerialWon = shot.AerialWon,
            IsDeflected = shot.Deflected,
        };
    }

    private static IEnumerable<ShotFreezeFrameRow> MapFreezeFrame(int matchId, int eventIndex, ShotDto shot) =>
        (shot.FreezeFrame ?? []).Select((frame, i) =>
        {
            var location = PitchPoint.Parse(frame.Location);
            return new ShotFreezeFrameRow(
                matchId,
                eventIndex,
                Seq: checked((byte)(i + 1)),
                frame.Player.Id,
                checked((byte)frame.Position.Id),
                location.X,
                location.Y,
                frame.Teammate);
        });

    private static LineupPositionRow MapLineupPosition(int matchId, int playerId, int i, LineupPositionDto position) => new()
    {
        MatchId = matchId,
        PlayerId = playerId,
        Seq = checked((byte)(i + 1)),
        PositionId = checked((byte)position.PositionId),
        FromSeconds = MatchClock.ToSeconds(position.From),
        ToSeconds = position.To is null ? null : MatchClock.ToSeconds(position.To),
        FromPeriod = position.FromPeriod,
        ToPeriod = position.ToPeriod,
        StartReason = position.StartReason,
        EndReason = position.EndReason,
    };

    private static short? AttributeId(IdName? attribute) =>
        attribute is null ? null : checked((short)attribute.Id);

    // Rounds to the scale of the target decimal column, the same way SQL Server would (half away from zero).
    private static decimal Round(decimal value, int decimals) =>
        Math.Round(value, decimals, MidpointRounding.AwayFromZero);
}
