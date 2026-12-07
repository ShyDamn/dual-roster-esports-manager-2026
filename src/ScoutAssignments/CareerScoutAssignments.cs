using HarmonyLib;
using PlayerList = Il2CppSystem.Collections.Generic.List<DataPlayer>;

namespace DualRoster.ScoutAssignments;

internal static class CareerScoutAssignments
{
    internal static ScoutAssignment Current()
    {
        if (CareerPath() is not { } path) return ScoutAssignment.Unrestricted;
        try { return ScoutAssignmentFile.Load(path); }
        catch (IOException error)
        {
            Plugin.Logger.LogWarning($"Could not read the scouting assignment: {error.Message}");
            return ScoutAssignment.Unrestricted;
        }
        catch (UnauthorizedAccessException error)
        {
            Plugin.Logger.LogWarning($"Could not read the scouting assignment: {error.Message}");
            return ScoutAssignment.Unrestricted;
        }
    }

    internal static bool Save(ScoutAssignment assignment)
    {
        if (CareerPath() is not { } path) return false;
        try
        {
            ScoutAssignmentFile.Save(path, assignment);
            return true;
        }
        catch (IOException error)
        {
            Plugin.Logger.LogWarning($"Could not save the scouting assignment: {error.Message}");
            return false;
        }
        catch (UnauthorizedAccessException error)
        {
            Plugin.Logger.LogWarning($"Could not save the scouting assignment: {error.Message}");
            return false;
        }
    }

    internal static bool Accepts(ScoutAssignment assignment, DataPlayer player) =>
        assignment.Matches(player.Country, player.Age, CountrySpellings.SameCountry);

    private static string? CareerPath()
    {
        var slot = SlotController.CurrentSlot;
        var root = MessagePackStorage.PATH;
        if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(slot) ||
            slot.Any(character => character is < '0' or > '9'))
            return null;
        return Path.Combine(root, slot, "DualRoster", $"scout-assignment-{GlobalValues.WorldSeed}.txt");
    }
}

[HarmonyPatch(typeof(ScoutEventEngine), nameof(ScoutEventEngine.CollectReportCandidates))]
internal static class ScoutReportAssignmentPatch
{
    private static void Postfix(DataTeam myTeam, PlayerList? __result)
    {
        if (__result == null || myTeam == null || myTeam.Id != GlobalValues.DataTeam?.Id) return;
        var assignment = CareerScoutAssignments.Current();
        if (!assignment.IsRestricted) return;
        for (var index = __result.Count - 1; index >= 0; index--)
        {
            var candidate = __result[index];
            if (candidate == null || !CareerScoutAssignments.Accepts(assignment, candidate))
                __result.RemoveAt(index);
        }
        if (__result.Count == 0) AddTargetedCandidates(myTeam, assignment, __result);
    }

    private static void AddTargetedCandidates(DataTeam team, ScoutAssignment assignment, PlayerList result)
    {
        var world = DataPlayers.List;
        if (world == null) return;
        var count = world.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        var candidates = new List<DataPlayer>();
        for (var index = 0; index < count; index++)
        {
            var player = world[index];
            if (player != null && !player.Retired && CareerScoutAssignments.Accepts(assignment, player) &&
                CanApproach(player, team))
                candidates.Add(player);
        }
        foreach (var player in candidates.OrderByDescending(player => player.Rating + 4 * player.Potential)
                     .ThenBy(player => player.Id, StringComparer.Ordinal).Take(24))
            result.Add(player);
    }

    private static bool CanApproach(DataPlayer player, DataTeam team) =>
        !DataTeam.IsOwnedByUser(player.TeamId) &&
        MarketBook.MayAcquire(player) == MarketVerdict.Allowed &&
        MarketBook.MayManagerSignForeigner(player) == MarketVerdict.Allowed &&
        MarketBook.MayJoinByGender(player, team) == MarketVerdict.Allowed &&
        MarketBook.MayApproachAfterMove(player, team) == MarketVerdict.Allowed &&
        !DataOffers.HasAgreedPendingDeal(player);
}

[HarmonyPatch(typeof(ScoutChatFeed), nameof(ScoutChatFeed.StillToBeHad))]
internal static class ScoutChatAssignmentPatch
{
    private static void Postfix(DataPlayer player, ref bool __result)
    {
        if (!__result || player == null) return;
        var assignment = CareerScoutAssignments.Current();
        if (assignment.IsRestricted) __result = CareerScoutAssignments.Accepts(assignment, player);
    }
}
