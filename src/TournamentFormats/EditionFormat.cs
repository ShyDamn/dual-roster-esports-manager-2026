using DualRoster.CareerQualifiers;
using DualRoster.RealTournamentCalendar;
using GameDate = Il2CppSystem.DateTime;
using NativeBuckets = Il2CppSystem.Collections.Generic.List<StageBucket>;
using NativeRounds = Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.Collections.Generic.List<StageBucket>>;
using NativeStages = Il2CppSystem.Collections.Generic.List<Stage>;

namespace DualRoster.TournamentFormats;

internal sealed class EditionFormat
{
    internal const string KrakowKey = "dr-calendar-2026-iem-krakow";
    internal const string ProLeagueKey = "dr-calendar-2026-epl-23";
    private const string RegionalSuffix = "-europe-open-league";

    private static readonly EditionFormat Krakow = new(24, -11, 8, KrakowStages, IsKrakow);
    private static readonly EditionFormat ProLeague = new(24, -14, 8, ProLeagueStages, IsProLeague);
    private static readonly EditionFormat Atlanta = new(16, -6, 0, AtlantaStages, IsAtlanta);
    private static readonly EditionFormat Regional = new(8, -6, 0, RegionalStages, IsRoundRobin);

    private readonly Func<GameDate, NativeStages> _create;
    private readonly Func<Stage, bool> _matches;
    private readonly int _firstDay;

    private EditionFormat(int fieldSize, int firstDay, int directSeeds, Func<GameDate, NativeStages> create,
        Func<Stage, bool> matches)
    {
        FieldSize = fieldSize;
        _firstDay = firstDay;
        DirectSeeds = directSeeds;
        _create = create;
        _matches = matches;
    }

    internal int FieldSize { get; }
    internal int DirectSeeds { get; }

    internal static RealTournamentEdition RegionalEdition(int year) => new(
        $"dr-calendar-{year}{RegionalSuffix}", $"European Open League {year}", TournamentType.T2,
        new DateTime(year, 9, 27), "", "", 80_000, "Dual Roster (modeled event)", Array.Empty<string>(), IsLan: false);

    internal static EditionFormat? ForEdition(RealTournamentEdition edition) => ForKey(edition.Key);

    internal static EditionFormat? ForTournament(DataTournament tournament)
    {
        var date = tournament.DateEnd;
        if (date.Year == 2026 && tournament.Tier == TournamentType.T1)
        {
            if (tournament.Name == "IEM Kraków 2026") return Krakow;
            if (tournament.Name == "ESL Pro League Season 23") return ProLeague;
            if (tournament.Name == "IEM Atlanta 2026") return Atlanta;
        }
        return ForKey(tournament.CupId) ?? ForKey(tournament.Id);
    }

    private static EditionFormat? ForKey(string? key) => key switch
    {
        KrakowKey => Krakow,
        ProLeagueKey => ProLeague,
        AtlantaQualifierFormat.LanKey => Atlanta,
        _ when key?.EndsWith(RegionalSuffix, StringComparison.Ordinal) == true => Regional,
        _ => null,
    };

    internal static bool IsRegional(DataTournament tournament) => ReferenceEquals(ForTournament(tournament), Regional);
    internal static bool IsProLeagueEdition(DataTournament tournament) => ReferenceEquals(ForTournament(tournament), ProLeague);

    internal bool IsApplied(DataTournament tournament) => tournament.Stages is { Count: > 0 } stages && _matches(stages[0]) &&
        (ReferenceEquals(this, Regional) || EditionStageRules.Bronze(stages[stages.Count - 1]) != null);

    internal static EditionFormat? Active(DataTournament tournament) => ForTournament(tournament) is { } format &&
        format.IsApplied(tournament) ? format : null;

    internal GameDate Start(DataTournament tournament) => tournament.DateEnd.Date.AddDays(_firstDay);

    internal bool Apply(DataTournament tournament)
    {
        if (!RealTournamentSchedule.IsUncommitted(tournament) || tournament.PreTournamentNoticeSent ||
            tournament.Stages?.ToArray().Any(stage => stage.Participants?.Count > 0) == true || IsApplied(tournament)) return false;

        var stages = _create(tournament.DateEnd.Date);
        tournament.Stages = stages;
        tournament.CurrentStageIndex = 0;
        tournament._initialized = false;
        return true;
    }

    private static NativeStages KrakowStages(GameDate final)
    {
        var playIn = new DoubleEliminationGroupStage(StageType.Stage1);
        playIn.SetupBuckets(final.AddDays(-11));
        var orders = playIn.Rounds[0].ToArray().Concat(playIn.Rounds[1].ToArray()).Concat(playIn.Rounds[2].ToArray());
        var firstThree = new[] { new NativeBuckets(), new NativeBuckets(), new NativeBuckets() };
        foreach (var bucket in orders)
        {
            var round = bucket.Wins + bucket.Loses;
            if (bucket.Wins >= 2 || round > 2) continue;
            firstThree[round].Add(bucket);
            bucket.DateTime = final.AddDays(round - 11).AddHours(12);
        }
        SetRounds(playIn, firstThree);

        var groups = Groups(final.AddDays(-8), StageType.Stage2);
        var playoff = GroupPlayoff(final);
        return List(playIn, groups, playoff);
    }

    private static NativeStages ProLeagueStages(GameDate final)
    {
        var first = new SwissStage(SwissSeriesMode.AllBo3, StageType.Stage1);
        var second = new SwissStage(SwissSeriesMode.AllBo3, StageType.Stage2);
        first.SetupBuckets(final.AddDays(-14).AddHours(12));
        second.SetupBuckets(final.AddDays(-9).AddHours(12));
        SetStartTimes(first, 12);
        SetStartTimes(second, 12);
        var playoff = new PlayOffStage(StageType.Playoff);
        SetupPlayoff(playoff, final);
        return List(first, second, playoff);
    }

    private static NativeStages AtlantaStages(GameDate final) => List(Groups(final.AddDays(-6), StageType.GroupStage), GroupPlayoff(final));

    private static DoubleEliminationGroupStage Groups(GameDate start, StageType type)
    {
        var groups = new DoubleEliminationGroupStage(type);
        groups.SetupBuckets(start);
        for (var round = 0; round < groups.Rounds.Count; round++)
        {
            var date = start.AddDays(round).AddHours(12);
            foreach (var bucket in groups.Rounds[round]) bucket.DateTime = date;
        }
        return groups;
    }

    private static GroupSeededPlayOffStage GroupPlayoff(GameDate final)
    {
        var playoff = new GroupSeededPlayOffStage(StageType.Playoff);
        SetupPlayoff(playoff, final);
        return playoff;
    }

    private static void SetupPlayoff(PlayOffStage playoff, GameDate final)
    {
        playoff.PartCount = 8;
        playoff.SetupBuckets(final.AddDays(-2));
        for (var round = 0; round < playoff.Rounds.Count; round++)
        {
            foreach (var bucket in playoff.Rounds[round])
            {
                var championship = bucket.TypeMatch == TypeMatch.FINAL;
                bucket.DateTime = championship ? final.AddHours(18) : final.AddDays(round - 2).AddHours(12);
                bucket.SeriesType = championship ? SeriesType.Bo5 : SeriesType.Bo3;
            }
        }

        var bronze = new StageBucket(2, 1, SeriesType.Bo3, TypeMatch.SEMI_FINAL, 1, final.AddHours(14), EditionStageRules.BronzeGroup);
        var rounds = new[] { playoff.Rounds[0], playoff.Rounds[1], new NativeBuckets(), playoff.Rounds[2] };
        rounds[2].Add(bronze);
        SetRounds(playoff, rounds);
    }

    private static NativeStages RegionalStages(GameDate final)
    {
        var stage = new PlayOffStage(StageType.GroupStage);
        var rounds = new NativeBuckets[7];
        for (var round = 0; round < rounds.Length; round++)
        {
            rounds[round] = new NativeBuckets();
            var date = round == 1 ? final.AddDays(-6).AddHours(17) : final.AddDays(round - 6).AddHours(12);
            rounds[round].Add(new StageBucket(round, 0, SeriesType.Bo3, TypeMatch.GROUP, 4,
                date, EditionStageRules.LeagueGroup));
        }
        SetRounds(stage, rounds);
        return List(stage);
    }

    private static void SetRounds(Stage stage, IReadOnlyList<NativeBuckets> rounds)
    {
        stage.Rounds = new NativeRounds();
        stage._allBuckets = new NativeBuckets();
        for (var round = 0; round < rounds.Count; round++) stage.SetupRound(round, rounds[round]);
    }

    private static void SetStartTimes(Stage stage, int hour)
    {
        foreach (var round in stage.Rounds)
        foreach (var bucket in round.Value)
            bucket.DateTime = bucket.DateTime.Date.AddHours(hour);
    }

    private static NativeStages List(params Stage[] stages)
    {
        var result = new NativeStages();
        foreach (var stage in stages) result.Add(stage);
        return result;
    }

    internal static bool IsKrakow(Stage stage) => stage.StageType == StageType.Stage1 &&
        stage.TryCast<DoubleEliminationGroupStage>() != null && stage.Rounds.Count == 3;

    internal static bool IsKrakowGroups(Stage stage) => stage.StageType == StageType.Stage2 &&
        stage.TryCast<DoubleEliminationGroupStage>() != null;

    private static bool IsProLeague(Stage stage) => stage.StageType == StageType.Stage1 &&
        stage.TryCast<SwissStage>() is { SeriesMode: SwissSeriesMode.AllBo3 };

    private static bool IsAtlanta(Stage stage) => stage.StageType == StageType.GroupStage &&
        stage.TryCast<DoubleEliminationGroupStage>() != null;

    internal static bool IsRoundRobin(Stage stage) => stage.StageType == StageType.GroupStage &&
        stage.Rounds is { Count: 7 } rounds && rounds.TryGetValue(0, out var first) &&
        first is { Count: 1 } && first[0].GroupIndex == EditionStageRules.LeagueGroup;
}
