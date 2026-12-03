namespace DualRoster.OpenCups;

internal enum OpenCupsStage
{
    OpenCup,
    RegionalFinal,
    ProLeague
}

internal enum OpenCupsStatus
{
    Active,
    Eliminated,
    SlotMissed,
    Complete
}

internal enum OpenCupsReason
{
    None,
    DidNotWin,
    CoreChanged,
    WaitingForRegistration,
    CupEntryUnavailable,
    NextEventUnavailable,
    ProLeagueFinished,
    NoFinalPlacement
}

internal sealed record OpenCupsPath(
    string TeamId,
    string OpenCupId,
    string RegionalFinalId,
    string ProLeagueId,
    string[] CorePlayerIds,
    OpenCupsStage Stage,
    OpenCupsStatus Status,
    OpenCupsReason Reason)
{
    internal string CurrentEventId => Stage switch
    {
        OpenCupsStage.OpenCup => OpenCupId,
        OpenCupsStage.RegionalFinal => RegionalFinalId,
        _ => ProLeagueId
    };

    internal string NextEventId => Stage switch
    {
        OpenCupsStage.OpenCup => RegionalFinalId,
        OpenCupsStage.RegionalFinal => ProLeagueId,
        _ => ""
    };
}

internal sealed record OpenCupsAdvance(OpenCupsPath Path, string? NativeSlotEventId);
internal sealed record OpenCupsEventWindow(DateTime Start, DateTime Qualification, DateTime End);

internal static class OpenCupsPolicy
{
    internal const int CoreSize = 5;
    internal const int RequiredCore = 3;

    internal static OpenCupsPath Start(
        string teamId,
        string openCupId,
        string regionalFinalId,
        string proLeagueId,
        IEnumerable<string> corePlayerIds)
    {
        var ids = new[] { teamId, openCupId, regionalFinalId, proLeagueId };
        if (ids.Any(string.IsNullOrWhiteSpace) || ids.Any(x => x.Length > 256))
            throw new ArgumentException("Team and native event ids must be present and bounded.");
        if (new[] { openCupId, regionalFinalId, proLeagueId }.Distinct(StringComparer.Ordinal).Count() != 3)
            throw new ArgumentException("The path requires three distinct native tournament ids.");

        var core = corePlayerIds?.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray()
            ?? throw new ArgumentNullException(nameof(corePlayerIds));
        if (core.Length != CoreSize || core.Any(x => x.Length > 256))
            throw new ArgumentException("The starting core must contain five distinct player ids.", nameof(corePlayerIds));

        return new(teamId, openCupId, regionalFinalId, proLeagueId, core,
            OpenCupsStage.OpenCup, OpenCupsStatus.Active, OpenCupsReason.None);
    }

    internal static OpenCupsAdvance Advance(
        OpenCupsPath path,
        bool finished,
        int? place,
        IEnumerable<string> currentCore,
        bool nextSlotOpen)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.Status != OpenCupsStatus.Active || !finished)
            return new(path, null);

        if (place is null or <= 0)
            return new(path with { Status = OpenCupsStatus.Eliminated, Reason = OpenCupsReason.NoFinalPlacement }, null);

        if (path.Stage == OpenCupsStage.ProLeague)
        {
            return new(path with { Status = OpenCupsStatus.Complete, Reason = OpenCupsReason.ProLeagueFinished }, null);
        }

        if (place != 1)
            return new(path with { Status = OpenCupsStatus.Eliminated, Reason = OpenCupsReason.DidNotWin }, null);

        if (!RetainsMajority(path.CorePlayerIds, currentCore))
            return new(path with { Status = OpenCupsStatus.Eliminated, Reason = OpenCupsReason.CoreChanged }, null);

        if (!nextSlotOpen)
            return new(path with { Status = OpenCupsStatus.SlotMissed, Reason = OpenCupsReason.NextEventUnavailable }, null);

        var next = path.Stage == OpenCupsStage.OpenCup ? OpenCupsStage.RegionalFinal : OpenCupsStage.ProLeague;
        return new(path with { Stage = next, Reason = OpenCupsReason.None }, path.NextEventId);
    }

    internal static OpenCupsPath WaitForRegistration(OpenCupsPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.Status == OpenCupsStatus.Active && path.Stage != OpenCupsStage.ProLeague
            ? path with { Reason = OpenCupsReason.WaitingForRegistration }
            : path;
    }

    internal static OpenCupsPath EnterOpenCup(OpenCupsPath path, IEnumerable<string> currentCore)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.Status != OpenCupsStatus.Active || path.Stage != OpenCupsStage.OpenCup)
            throw new InvalidOperationException("Only an active Open Cup path can capture its entry lineup.");
        var core = currentCore?.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray()
            ?? throw new ArgumentNullException(nameof(currentCore));
        if (core.Length != CoreSize || core.Any(x => x.Length > 256))
            throw new ArgumentException("The Open Cup entry lineup must contain five distinct players.", nameof(currentCore));
        return path with { CorePlayerIds = core, Reason = OpenCupsReason.None };
    }

    internal static bool RetainsMajority(IEnumerable<string> originalCore, IEnumerable<string> currentCore)
    {
        if (originalCore == null || currentCore == null) return false;
        var original = originalCore.Where(x => !string.IsNullOrWhiteSpace(x)).ToHashSet(StringComparer.Ordinal);
        var current = currentCore.Where(x => !string.IsNullOrWhiteSpace(x)).ToHashSet(StringComparer.Ordinal);
        return original.Count == CoreSize && current.Count >= RequiredCore && original.Count(current.Contains) >= RequiredCore;
    }

    internal static bool HasStaggeredSchedule(
        DateTime today,
        OpenCupsEventWindow openCup,
        OpenCupsEventWindow regionalFinal,
        OpenCupsEventWindow proLeague)
    {
        return ValidOpenCup(today, openCup) && ValidAfter(regionalFinal, openCup.End) && ValidAfter(proLeague, regionalFinal.End);
    }

    private static bool ValidOpenCup(DateTime today, OpenCupsEventWindow window) =>
        window.Start.Date > today.Date && window.Qualification.Date > today.Date && window.End.Date >= window.Start.Date;

    private static bool ValidAfter(OpenCupsEventWindow next, DateTime previousEnd) =>
        next.Start.Date > previousEnd.Date && next.Qualification.Date > previousEnd.Date &&
        next.End.Date > previousEnd.Date && next.End.Date >= next.Start.Date;
}
