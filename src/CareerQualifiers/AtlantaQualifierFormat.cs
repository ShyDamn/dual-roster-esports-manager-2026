using DualRoster.RealTournamentCalendar;

namespace DualRoster.CareerQualifiers;

internal enum AtlantaQualifierRole { None, Open, Closed, Lan }

internal static class AtlantaQualifierFormat
{
    internal const string OpenKey = "dr-calendar-2026-iem-atlanta-global-open";
    internal const string ClosedKey = "dr-calendar-2026-iem-atlanta-global-closed";
    internal const string LanKey = "dr-calendar-2026-iem-atlanta";
    internal const string LanName = "IEM Atlanta 2026";
    internal const int FieldSize = 16;
    internal const int OpenPlaces = 4;
    internal const int GlobalLanPlaces = 2;
    internal const int FirstClosedInvite = 12;
    private const string Source = "https://pro.eslgaming.com/tour/2025/11/esl-pro-tour-qualifiers-2026/";

    internal static Il2CppSystem.DateTime InviteDay => new(2026, 2, 2);

    internal static IReadOnlyList<RealTournamentEdition> Editions { get; } = new[]
    {
        new RealTournamentEdition(OpenKey, LanName + " Global Open Qualifier", TournamentType.T2,
            new DateTime(2026, 2, 8), "", "", 0, Source, Array.Empty<string>(), IsLan: false),
        new RealTournamentEdition(ClosedKey, LanName + " Global Closed Qualifier", TournamentType.T2,
            new DateTime(2026, 2, 12), "", "", 0, Source, Array.Empty<string>(), IsLan: false)
    };

    internal static AtlantaQualifierRole GetRole(DataTournament? tournament)
    {
        if (tournament is null) return AtlantaQualifierRole.None;
        if (tournament.CupId == OpenKey || tournament.Id == OpenKey) return AtlantaQualifierRole.Open;
        if (tournament.CupId == ClosedKey || tournament.Id == ClosedKey) return AtlantaQualifierRole.Closed;
        return tournament.IsLan && tournament.DateEnd.Year == 2026 &&
            (tournament.CupId == LanKey || tournament.Id == LanKey || tournament.Name == LanName)
            ? AtlantaQualifierRole.Lan : AtlantaQualifierRole.None;
    }

    internal static DataTournament? Find(AtlantaQualifierRole role)
    {
        if (role == AtlantaQualifierRole.None) return null;
        var month = role == AtlantaQualifierRole.Lan ? 5 : 2;
        var start = new Il2CppSystem.DateTime(2026, month, 1);
        return DataTournaments.GetByDateRange(start, start.AddMonths(1), null).ToArray()
            .FirstOrDefault(tournament => GetRole(tournament) == role);
    }

    internal static AtlantaBracketPlan? Plan(AtlantaQualifierRole role) => role switch
    {
        AtlantaQualifierRole.Open => AtlantaBracketPlan.Open,
        AtlantaQualifierRole.Closed => AtlantaBracketPlan.Closed,
        _ => null
    };
}
