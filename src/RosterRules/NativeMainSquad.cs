using HarmonyLib;
using NativeIds = Il2CppSystem.Collections.Generic.List<string>;

namespace DualRoster.RosterRules;

internal static class NativeMainSquad
{
    private static readonly Action<DataTeam, NativeIds?> Assign =
        AccessTools.PropertySetter(typeof(DataTeam), "<MainSquad>k__BackingField")
            ?.CreateDelegate<Action<DataTeam, NativeIds?>>()
        ?? throw new MissingMethodException("The validated native MainSquad field setter is unavailable.");

    internal static void SetWithoutNotification(DataTeam team, NativeIds? players) => Assign(team, players);
}
