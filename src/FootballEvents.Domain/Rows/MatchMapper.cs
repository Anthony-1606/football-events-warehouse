using FootballEvents.Domain.StatsBomb;

namespace FootballEvents.Domain.Rows;

/// <summary>
/// Turns the StatsBomb files of one match into flat rows. Pure: no I/O, so every rule is unit tested.
/// </summary>
public static class MatchMapper
{
    public static MatchRows Map(MatchDto match, IReadOnlyList<EventDto> events, IReadOnlyList<LineupTeamDto> lineups)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(lineups);

        var eventRows = new List<EventRow>(events.Count);
        var passRows = new List<PassRow>();
        var shotRows = new List<ShotRow>();

        foreach (var e in events)
        {
            eventRows.Add(MapEvent(match.MatchId, e));

            if (e.Pass is { } pass)
            {
                passRows.Add(MapPass(match.MatchId, e.Index, pass));
            }

            if (e.Shot is { } shot)
            {
                shotRows.Add(MapShot(match.MatchId, e.Index, shot));
            }
        }

        return new MatchRows(
            MapMatch(match),
            MapTeams(match),
            MapPlayers(events, lineups),
            MapLookups(events),
            eventRows,
            passRows,
            shotRows);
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

    private static List<LookupRow> MapLookups(IReadOnlyList<EventDto> events)
    {
        // Duplicates are removed only when category, id and name all match. If StatsBomb ever gives one id
        // two names, both rows survive and etl.LoadMatch rejects the match instead of silently picking one.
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
            }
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

    private static short? AttributeId(IdName? attribute) =>
        attribute is null ? null : checked((short)attribute.Id);

    // Rounds to the scale of the target decimal column, the same way SQL Server would (half away from zero).
    private static decimal Round(decimal value, int decimals) =>
        Math.Round(value, decimals, MidpointRounding.AwayFromZero);
}
