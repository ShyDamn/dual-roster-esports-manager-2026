using HarmonyLib;

namespace DualRoster.IdentityMessaging;

[HarmonyPatch(typeof(EmailView), nameof(EmailView.SetupHeader), new[] { typeof(DataEmail) })]
internal static class EmailHeaderIdentityMessagingPatch
{
    [HarmonyPostfix]
    private static void Postfix(EmailView __instance) => IdentityMessageDisplay.ApplyEmailHeader(__instance);
}

[HarmonyPatch(typeof(EmailView), nameof(EmailView.SetupBody), new[] { typeof(DataEmail) })]
internal static class EmailBodyIdentityMessagingPatch
{
    [HarmonyPostfix]
    private static void Postfix(EmailView __instance) => IdentityMessageDisplay.ApplyEmailBody(__instance);
}

[HarmonyPatch(typeof(EmailRow), nameof(EmailRow.Init), new[] { typeof(DataEmail), typeof(EmailView) })]
internal static class EmailRowIdentityMessagingPatch
{
    [HarmonyPostfix]
    private static void Postfix(EmailRow __instance) => IdentityMessageDisplay.ApplyEmailRow(__instance);
}

[HarmonyPatch(typeof(HomeKeyEvent), nameof(HomeKeyEvent.Setup), new[] { typeof(KeyEvent) })]
internal static class HomeEventIdentityMessagingPatch
{
    [HarmonyPostfix]
    private static void Postfix(HomeKeyEvent __instance)
    {
        if (__instance.txt == null) return;
        var current = __instance.txt.text;
        var replacement = IdentityMessageDisplay.RestoreVisibleNames(current);
        if (!string.Equals(current, replacement, StringComparison.Ordinal)) __instance.txt.text = replacement;
    }
}
