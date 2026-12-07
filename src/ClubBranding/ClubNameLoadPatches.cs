using HarmonyLib;

namespace DualRoster.ClubBranding;

[HarmonyPatch(typeof(SlotController), nameof(SlotController.LoadSlot))]
internal static class ClubNameNativeSaveLoad
{
    private static void Postfix(string __0, SlotController.SlotData? __result) =>
        ClubNames.RestoreSave(__0, __result);
}

[HarmonyPatch(typeof(TopMenuLogoAndName), nameof(TopMenuLogoAndName.Init))]
internal static class ClubNameNativeHeader
{
    private static void Prefix() => ClubNames.RestoreActiveTeam();
}
