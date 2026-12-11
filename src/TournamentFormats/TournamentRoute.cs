using DualRoster.CareerQualifiers;
using DualRoster.Identity;
using DualRoster.Shared;

namespace DualRoster.TournamentFormats;

internal sealed class TournamentRoute
{
    internal DataTournament Tournament { get; }
    internal TournamentRosterRoute Main { get; }
    internal TournamentRosterRoute? Academy { get; }
    internal AtlantaTournamentRoute? Atlanta { get; }

    internal TournamentRoute(DataTournament tournament, DataTeam main, DataTeam? academy, long today,
        IReadOnlyCollection<DataMatch>? matches = null)
    {
        Tournament = tournament;
        Atlanta = AtlantaTournamentRoute.Find(tournament);
        matches ??= OwnMatchesToday(tournament, main, academy, today);
        var possible = matches.Count == 0 ? Array.Empty<int>() : TournamentMatchDay.PossibleLaterSlots(tournament);
        var places = tournament.State == TournamentState.Finished ? DataTournaments.GetHistoryRow(tournament.Id)?.Places : null;
        Main = new TournamentRosterRoute(this, main, UiText.Main, matches, possible, ArchivedPlace(main));
        if (academy is { IsDisbanded: false })
            Academy = new TournamentRosterRoute(this, academy, UiText.Academy, matches, possible, ArchivedPlace(academy));

        int ArchivedPlace(DataTeam team) => places != null && places.TryGetValue(team.Id, out var place) ? place : 0;
    }

    internal bool ShowInOverview => Atlanta != null || Main.HasEntry || Academy?.HasEntry == true;

    internal IEnumerable<TournamentRosterRoute> Rosters()
    {
        yield return Main;
        if (Academy != null) yield return Academy;
    }

    internal static bool IsToday(DataMatch match, long today) => new DateTime(match.Date.Ticks).Date.Ticks == today;

    internal static bool HasTeam(DataMatch match, string teamId) => match.Team1Id == teamId || match.Team2Id == teamId;

    internal static string Clock(int minutes) => FormattableString.Invariant($"{minutes / 60:00}:{minutes % 60:00}");

    private static DataMatch[] OwnMatchesToday(DataTournament tournament, DataTeam main, DataTeam? academy, long today)
    {
        var matches = new Dictionary<string, DataMatch>(StringComparer.Ordinal);
        if (GlobalValues.TodayMatches is { } queue)
            foreach (var match in queue)
                if (match.TournamentId == tournament.Id) Add(match);
        if (tournament.MatchIdList is { } ids)
            foreach (var id in ids)
                if (!matches.ContainsKey(id) && MatchStorage.Get(id) is { } match) Add(match);
        return matches.Values.ToArray();

        void Add(DataMatch match)
        {
            if (IsToday(match, today) && (HasTeam(match, main.Id) || academy != null && HasTeam(match, academy.Id)))
                matches.TryAdd(match.Id, match);
        }
    }
}

internal sealed class TournamentRosterRoute
{
    internal string Name { get; }
    internal bool HasEntry { get; }
    internal string Status { get; }
    internal string? NextSeries { get; }
    internal string? LaterSeries { get; }
    internal int NextMinute { get; }

    internal TournamentRosterRoute(TournamentRoute route, DataTeam team, string name,
        IReadOnlyCollection<DataMatch> matches, IReadOnlyCollection<int> possibleSlots, int archivedPlace)
    {
        Name = name;
        var tournament = route.Tournament;
        var own = matches.Where(match => TournamentRoute.HasTeam(match, team.Id)).Select(match => new ScheduledSeries(match))
            .OrderBy(item => item.Minute ?? int.MaxValue).ThenBy(item => item.Match.Id, StringComparer.Ordinal).ToArray();
        var pending = own.Where(item => !item.Match.IsMatchOver).ToArray();
        var entry = tournament.Participants != null && tournament.Participants.TryGetValue(team.Id, out var state) ? state : null;
        var stage = FindStage(tournament, team.Id);
        var place = archivedPlace > 0 ? archivedPlace : FinishPlace(tournament, team.Id);
        var earned = route.Atlanta?.EarnedStatus(team.Id);
        var hasMatchToday = own.Length > 0;
        HasEntry = entry != null || stage != null || place > 0 || earned != null || hasMatchToday;
        var isStillPlaying = pending.Length > 0 || (tournament.State is TournamentState.Qualification or TournamentState.InProgress &&
            entry?.IsActive == true && stage?.Record.IsEliminated != true);
        var status = DescribeStatus(tournament, entry, stage, pending.FirstOrDefault()?.Match, place);
        Status = WithQualification(status, earned, route.Atlanta?.Advances(team.Id) == true || entry == null && place == 0);
        NextMinute = pending.FirstOrDefault()?.Minute ?? int.MaxValue;
        NextSeries = pending.FirstOrDefault()?.Label(team.Id);
        var lastKnown = own.Where(item => item.Minute.HasValue).Select(item => item.Minute!.Value).DefaultIfEmpty(-1).Max();
        LaterSeries = DescribeLaterSeries(pending,
            isStillPlaying && hasMatchToday && stage?.Record.IsAdvanced != true
                ? possibleSlots.Where(minute => minute > lastKnown)
                : Array.Empty<int>());
    }

    private static string WithQualification(string status, string? earned, bool useOnlyEarned) =>
        earned == null ? status : useOnlyEarned ? earned : $"{status} · {earned}";

    private static int FinishPlace(DataTournament tournament, string teamId)
    {
        if (tournament.State != TournamentState.Finished || tournament.FinalList is not { } standings) return 0;
        foreach (var row in standings)
            if (row?.TeamId == teamId) return row.Place;
        return 0;
    }

    private static StageStanding? FindStage(DataTournament tournament, string teamId)
    {
        if (tournament.State is not (TournamentState.Qualification or TournamentState.InProgress) ||
            tournament.Stages is not { Count: > 0 } stages) return null;
        var start = Math.Min(tournament.CurrentStageIndex, stages.Count - 1);
        for (var index = start; index >= 0; index--)
            if (At(index) is { } current) return current;
        for (var index = start + 1; index < stages.Count; index++)
            if (At(index) is { } later) return later;
        return null;

        StageStanding? At(int index)
        {
            var stage = stages[index];
            if (stage?.Participants == null) return null;
            foreach (var record in stage.Participants)
                if (record?.TeamId == teamId)
                    return new StageStanding(stage, record, index > start, index + 1 < stages.Count ? stages[index + 1] : null);
            return null;
        }
    }

    private static string DescribeStatus(DataTournament tournament, TeamTournamentState? entry,
        StageStanding? stage, DataMatch? next, int place)
    {
        if (place == 1) return UiText.T("Победа в турнире", "Tournament winner");
        if (place > 1) return UiText.T($"Место {place}", $"Place {place}");
        if (stage?.Record.IsEliminated == true)
            return UiText.T($"Выбыла · {StageName(stage.Stage)}", $"Eliminated · {StageName(stage.Stage)}");
        if (next?.Type == TypeMatch.QUALIFICATION) return UiText.T("Отбор", "Qualification");
        if (stage != null) return DescribeStage(stage, next);
        return DescribeEntry(tournament.State, entry);
    }

    private static string DescribeStage(StageStanding stage, DataMatch? next)
    {
        var name = StageName(stage.Stage);
        if (stage.Upcoming && next == null)
            return UiText.T($"Ожидает начала ({name})", $"Waiting to enter ({name})");
        if (stage.Record.IsAdvanced && next == null)
            return stage.NextStage == null ? UiText.T("Этап пройден", "Stage cleared") :
                UiText.T($"Выход в следующий этап ({StageName(stage.NextStage)})", $"Advanced to {StageName(stage.NextStage)}");
        var matchPhase = MatchPhase(next?.Type);
        var phase = matchPhase == null ? name : $"{name} · {matchPhase}";
        return stage.Record.Games > 0 && stage.Stage.StageType is not StageType.Playoff
            ? $"{phase} · {stage.Record.Wins}–{stage.Record.Loses}"
            : phase;
    }

    private static string DescribeEntry(TournamentState state, TeamTournamentState? entry)
    {
        if (entry == null) return UiText.T("Без участия", "No entry");
        if (state == TournamentState.Finished) return UiText.T("Турнир завершён", "Event finished");
        if (state == TournamentState.Registration) return UiText.T("Заявка подана", "Entered");
        return entry.EntryState switch
        {
            TournamentEntryState.Stage1 => StageName(StageType.Stage1),
            TournamentEntryState.Stage2 => StageName(StageType.Stage2),
            TournamentEntryState.Stage3 => StageName(StageType.Stage3),
            TournamentEntryState.AutoQualified => UiText.T("Прямое место в сетке", "Direct bracket place"),
            TournamentEntryState.Qualified => UiText.T("Место в основной сетке", "Qualified for main draw"),
            TournamentEntryState.InQualifier when !entry.IsActive => UiText.T("Выбыла из отбора", "Eliminated in qualification"),
            TournamentEntryState.InQualifier => UiText.T("Отбор", "Qualification"),
            _ => UiText.T("Заявка подана", "Entered")
        };
    }

    private static string StageName(Stage stage)
    {
        if (EditionFormat.IsKrakow(stage)) return UiText.T("Плей-ин", "Play-in");
        if (EditionFormat.IsKrakowGroups(stage)) return UiText.T("Групповой этап", "Group stage");
        if (EditionFormat.IsRoundRobin(stage)) return UiText.T("Круговой этап", "Round robin");
        return StageName(stage.StageType);
    }

    private static string StageName(StageType stage) => stage switch
    {
        StageType.Stage1 => UiText.T("Этап 1", "Stage 1"),
        StageType.Stage2 => UiText.T("Этап 2", "Stage 2"),
        StageType.Stage3 => UiText.T("Этап 3", "Stage 3"),
        StageType.Playoff => UiText.T("Плей-офф", "Playoffs"),
        _ => UiText.T("Групповой этап", "Group stage")
    };

    private static string? MatchPhase(TypeMatch? type) => type switch
    {
        TypeMatch.UB_QUARTER or TypeMatch.UB_SEMI_FINAL or TypeMatch.UB_FINAL => UiText.T("Верхняя сетка", "Upper bracket"),
        TypeMatch.LB_ROUND_1 or TypeMatch.LB_QUARTER or TypeMatch.LB_SEMI_FINAL or TypeMatch.LB_FINAL =>
            UiText.T("Нижняя сетка", "Lower bracket"),
        TypeMatch.QUARTER => UiText.T("Четвертьфинал", "Quarterfinal"),
        TypeMatch.SEMI_FINAL => UiText.T("Полуфинал", "Semifinal"),
        TypeMatch.FINAL or TypeMatch.UB_GRAND_FINAL => UiText.T("Финал", "Final"),
        _ => null
    };

    private static string? DescribeLaterSeries(IReadOnlyList<ScheduledSeries> pending, IEnumerable<int> possibleSlots)
    {
        var lines = new List<string>();
        var confirmed = pending.Skip(1).Select(item => item.TimeAndFormat).ToArray();
        if (confirmed.Length > 0)
            lines.Add(UiText.T($"Далее сегодня · {string.Join(", ", confirmed)}", $"Later today · {string.Join(", ", confirmed)}"));
        var possible = possibleSlots.Select(TournamentRoute.Clock).ToArray();
        if (possible.Length > 0)
            lines.Add(UiText.T($"По итогам серии · {string.Join(", ", possible)}", $"Depending on result · {string.Join(", ", possible)}"));
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    private sealed record StageStanding(Stage Stage, TeamTournamentRecord Record, bool Upcoming, Stage? NextStage);

    private sealed class ScheduledSeries
    {
        internal DataMatch Match { get; }
        internal int? Minute { get; }
        internal ScheduledSeries(DataMatch match)
        {
            Match = match;
            Minute = TournamentMatchDay.TryDescribe(match, out var minute) ? minute : null;
        }

        internal string TimeAndFormat => Minute is { } minute ? $"{TournamentRoute.Clock(minute)} {Match.SeriesType}" : Match.SeriesType.ToString();

        internal string Label(string teamId)
        {
            var opponent = Match.Team1Id == teamId ? Match.Team2 : Match.Team1;
            var name = IdentityAliasRuntime.TeamDisplayName(opponent, UiText.T("Соперник уточняется", "Opponent pending"));
            return UiText.T($"Сегодня · {TimeAndFormat} · {name}", $"Today · {TimeAndFormat} · {name}");
        }
    }
}

internal sealed class AtlantaTournamentRoute
{
    internal DataTournament? Next { get; }
    internal string Title { get; }
    internal string? Places { get; }
    internal string? NextLabel { get; }
    private readonly HashSet<string> _qualified;
    private readonly HashSet<string> _earned;

    private AtlantaTournamentRoute(AtlantaQualifierRole role, DataTournament source, DataTournament? next,
        DataTournament? previous)
    {
        Next = next;
        _qualified = (previous == null ? Array.Empty<string>() : AtlantaQualifierRuntime.Earned(previous)).ToHashSet(StringComparer.Ordinal);
        _earned = AtlantaQualifierRuntime.Earned(source).ToHashSet(StringComparer.Ordinal);
        (Title, NextLabel) = role switch
        {
            AtlantaQualifierRole.Open => (UiText.T("Открытый отбор → закрытый отбор → LAN", "Open qualifier → Closed qualifier → LAN"),
                UiText.T("К закрытому отбору", "Go to closed qualifier")),
            AtlantaQualifierRole.Closed => (UiText.T("Закрытый отбор → LAN", "Closed qualifier → LAN"), UiText.T("К основной стадии", "Go to main event")),
            _ => (UiText.T("Основная стадия · LAN", "Main event · LAN"), null)
        };
        Places = role switch
        {
            AtlantaQualifierRole.Open => UiText.T($"Мест в закрытом отборе · {AtlantaQualifierFormat.OpenPlaces}",
                $"Closed qualifier places · {AtlantaQualifierFormat.OpenPlaces}"),
            AtlantaQualifierRole.Closed => UiText.T($"Мест на LAN · {AtlantaQualifierFormat.GlobalLanPlaces}",
                $"LAN places · {AtlantaQualifierFormat.GlobalLanPlaces}"),
            _ => null
        };
    }

    internal static AtlantaTournamentRoute? Find(DataTournament tournament)
    {
        var role = AtlantaQualifierFormat.GetRole(tournament);
        return role switch
        {
            AtlantaQualifierRole.Open => new AtlantaTournamentRoute(role, tournament,
                AtlantaQualifierFormat.Find(AtlantaQualifierRole.Closed), null),
            AtlantaQualifierRole.Closed => new AtlantaTournamentRoute(role, tournament,
                AtlantaQualifierFormat.Find(AtlantaQualifierRole.Lan), AtlantaQualifierFormat.Find(AtlantaQualifierRole.Open)),
            AtlantaQualifierRole.Lan => new AtlantaTournamentRoute(role, tournament, null,
                AtlantaQualifierFormat.Find(AtlantaQualifierRole.Closed)),
            _ => null
        };
    }

    internal string? EarnedStatus(string teamId)
    {
        if (Advances(teamId)) return UiText.T("Выход в следующий этап", "Qualified for the next event");
        return _qualified.Contains(teamId) ? UiText.T("Место получено через отбор", "Place earned through qualification") : null;
    }

    internal bool Advances(string teamId) => _earned.Contains(teamId);
}
