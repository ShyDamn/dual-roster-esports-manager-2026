namespace DualRoster.RosterRules;

internal enum TournamentRosterMode
{
    Disabled = 0,
    DirectVrsSimulation = 1,
    MajorInvitedCore = 2
}

internal enum RosterRuleFailure
{
    None = 0,
    UnsupportedMode,
    InvalidCore,
    DirectInviteCoreNotRetained,
    MajorCoreChanged,
    SubstituteMustBeOutsideCore,
    InvalidMatchLineup,
    UnregisteredMatchPlayer,
    MoreThanOneSubstitution,
    EmergencySubstituteNotNamed,
    MajorSubstituteRegionChanged,
    CoreOfThreeNotFielded
}

internal enum MajorVrsRegion
{
    Unknown = 0,
    Europe,
    Americas,
    Asia
}

internal static class MajorRegionalAssignment
{
    internal static MajorVrsRegion Of(IReadOnlyCollection<MajorVrsRegion>? regions)
    {
        if (regions is not { Count: RosterRulePolicy.CoreSize } || regions.Contains(MajorVrsRegion.Unknown))
            return MajorVrsRegion.Unknown;
        var counts = regions.GroupBy(region => region).ToDictionary(group => group.Key, group => group.Count());
        return new[] { MajorVrsRegion.Europe, MajorVrsRegion.Americas, MajorVrsRegion.Asia }
            .OrderByDescending(region => counts.GetValueOrDefault(region))
            .First();
    }

    internal static bool PreservesReplacement(IReadOnlyList<MajorVrsRegion>? coreRegions, int replacedCoreIndex,
        MajorVrsRegion substituteRegion, bool exactCountryMatch)
    {
        if (coreRegions is not { Count: RosterRulePolicy.CoreSize } || replacedCoreIndex is < 0 or >= RosterRulePolicy.CoreSize)
            return false;
        var original = Of(coreRegions.ToArray());
        if (original == MajorVrsRegion.Unknown || substituteRegion == MajorVrsRegion.Unknown)
            return exactCountryMatch;
        var next = coreRegions.ToArray();
        next[replacedCoreIndex] = substituteRegion;
        return Of(next) == original;
    }
}

internal static class RosterRulePolicy
{
    internal const int CoreSize = 5;
    internal const int DirectInviteMinimumCore = 3;

    internal static bool CanEditDraft(bool registrationOpen, bool alreadyRegistered, bool locked) =>
        registrationOpen && !alreadyRegistered && !locked;

    internal static RosterRuleFailure ValidateSubmission(
        TournamentRosterMode mode,
        IReadOnlyCollection<string>? invitedCore,
        IReadOnlyCollection<string>? registeredCore,
        string? emergencySubstituteId)
    {
        if (mode == TournamentRosterMode.Disabled) return RosterRuleFailure.None;
        if (mode is not (TournamentRosterMode.DirectVrsSimulation or TournamentRosterMode.MajorInvitedCore))
            return RosterRuleFailure.UnsupportedMode;
        if (!IsCore(invitedCore) || !IsCore(registeredCore)) return RosterRuleFailure.InvalidCore;
        if (!string.IsNullOrWhiteSpace(emergencySubstituteId) &&
            (invitedCore!.Contains(emergencySubstituteId, StringComparer.Ordinal) ||
             registeredCore!.Contains(emergencySubstituteId, StringComparer.Ordinal)))
            return RosterRuleFailure.SubstituteMustBeOutsideCore;

        var overlap = invitedCore!.Intersect(registeredCore!, StringComparer.Ordinal).Count();
        if (mode == TournamentRosterMode.DirectVrsSimulation && overlap < DirectInviteMinimumCore)
            return RosterRuleFailure.DirectInviteCoreNotRetained;
        if (mode == TournamentRosterMode.MajorInvitedCore && overlap != CoreSize)
            return RosterRuleFailure.MajorCoreChanged;
        return RosterRuleFailure.None;
    }

    internal static RosterRuleFailure ValidateMatchLineup(
        TournamentRosterMode mode,
        IReadOnlyCollection<string>? invitedCore,
        IReadOnlyCollection<string>? registeredCore,
        string? emergencySubstituteId,
        IReadOnlyCollection<string>? matchLineup,
        bool majorSubstituteKeepsRegionalAssignment)
    {
        var submissionFailure = ValidateSubmission(mode, invitedCore, registeredCore, emergencySubstituteId);
        if (submissionFailure != RosterRuleFailure.None) return submissionFailure;
        if (mode == TournamentRosterMode.Disabled) return RosterRuleFailure.None;
        if (registeredCore == null) return RosterRuleFailure.InvalidCore;
        if (!IsCore(matchLineup)) return RosterRuleFailure.InvalidMatchLineup;

        var submittedCore = registeredCore;
        var lineup = matchLineup!;
        var namedSubIsFielded = !string.IsNullOrWhiteSpace(emergencySubstituteId) &&
            lineup.Contains(emergencySubstituteId, StringComparer.Ordinal);
        var missingCore = submittedCore.Where(id => !lineup.Contains(id, StringComparer.Ordinal)).ToArray();
        if (missingCore.Length == 0)
        {
            if (lineup.Any(id => !submittedCore.Contains(id, StringComparer.Ordinal)))
                return RosterRuleFailure.UnregisteredMatchPlayer;
        }
        else
        {
            if (!namedSubIsFielded) return RosterRuleFailure.EmergencySubstituteNotNamed;
            if (missingCore.Length != 1) return RosterRuleFailure.MoreThanOneSubstitution;
            if (lineup.Count(id => !submittedCore.Contains(id, StringComparer.Ordinal)) != 1 ||
                !lineup.Contains(emergencySubstituteId!, StringComparer.Ordinal))
                return RosterRuleFailure.UnregisteredMatchPlayer;
            if (mode == TournamentRosterMode.MajorInvitedCore && !majorSubstituteKeepsRegionalAssignment)
                return RosterRuleFailure.MajorSubstituteRegionChanged;
        }

        if (mode == TournamentRosterMode.DirectVrsSimulation &&
            lineup.Intersect(invitedCore!, StringComparer.Ordinal).Count() < DirectInviteMinimumCore)
            return RosterRuleFailure.CoreOfThreeNotFielded;
        return RosterRuleFailure.None;
    }

    internal static bool IsValidSubstitute(
        TournamentRosterMode mode,
        string? emergencySubstituteId,
        string replacedCoreCountry,
        string substituteCountry)
    {
        if (string.IsNullOrWhiteSpace(emergencySubstituteId)) return false;
        if (mode == TournamentRosterMode.DirectVrsSimulation) return true;
        if (mode != TournamentRosterMode.MajorInvitedCore || string.IsNullOrWhiteSpace(replacedCoreCountry) ||
            string.IsNullOrWhiteSpace(substituteCountry)) return false;

        // Exact country equality is stricter than Valve's regional-assignment test,
        // but guarantees that replacing this one core player cannot change that assignment.
        return string.Equals(replacedCoreCountry.Trim(), substituteCountry.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsValidSubstitute(
        TournamentRosterMode mode,
        string? emergencySubstituteId,
        IReadOnlyList<MajorVrsRegion> invitedCoreRegions,
        int replacedCoreIndex,
        MajorVrsRegion substituteRegion,
        bool exactCountryMatch)
    {
        if (string.IsNullOrWhiteSpace(emergencySubstituteId)) return false;
        if (mode == TournamentRosterMode.DirectVrsSimulation) return true;
        return mode == TournamentRosterMode.MajorInvitedCore &&
            MajorRegionalAssignment.PreservesReplacement(invitedCoreRegions, replacedCoreIndex, substituteRegion, exactCountryMatch);
    }

    private static bool IsCore(IReadOnlyCollection<string>? ids) =>
        ids is { Count: CoreSize } &&
        ids.All(id => !string.IsNullOrWhiteSpace(id)) &&
        ids.Distinct(StringComparer.Ordinal).Count() == CoreSize;
}

internal sealed class TemporarySquadScope<TSquad> : IDisposable where TSquad : class
{
    private readonly TSquad _originalMain;
    private readonly TSquad _originalFull;
    private readonly Action<TSquad> _setMain;
    private readonly Action<TSquad> _setFull;
    private bool _disposed;

    internal TemporarySquadScope(
        TSquad originalMain,
        TSquad originalFull,
        TSquad temporary,
        Action<TSquad> setMain,
        Action<TSquad> setFull)
    {
        _originalMain = originalMain;
        _originalFull = originalFull;
        _setMain = setMain;
        _setFull = setFull;
        try
        {
            _setMain(temporary);
            _setFull(temporary);
        }
        catch
        {
            Restore();
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Restore();
    }

    private void Restore()
    {
        Exception? firstFailure = null;
        try { _setFull(_originalFull); }
        catch (Exception e) { firstFailure = e; }
        try { _setMain(_originalMain); }
        catch (Exception e) { firstFailure ??= e; }
        if (firstFailure != null) throw new InvalidOperationException("The native squad could not be fully restored.", firstFailure);
    }
}
