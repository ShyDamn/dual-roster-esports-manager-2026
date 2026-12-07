using HarmonyLib;
using UnityEngine;

namespace DualRoster.ClubBranding;

[HarmonyPatch(typeof(ImageLoader), nameof(ImageLoader.Init))]
internal static class ClubLogoImageLoaderPatch
{
    // The game resolves a TEAM's LogoKey inside Init. Keep the original team ID for that synchronous call.
    [ThreadStatic] internal static string? NativeTeamId;

    private static void Prefix(string id, ImageLoaderType type, out string? __state)
    {
        __state = NativeTeamId;
        NativeTeamId = type == ImageLoaderType.TEAM ? id : null;
    }

    private static void Postfix(ImageLoader __instance, string id, ImageLoaderType type)
    {
        if (type == ImageLoaderType.TEAM && ClubLogo.TryGetByNativeKey(id, true, out var sprite))
            __instance.ApplySprite(sprite);
    }

    private static void Finalizer(string? __state) => NativeTeamId = __state;
}

[HarmonyPatch(typeof(CustomAssetOverride), nameof(CustomAssetOverride.TryLoadOverride))]
internal static class ClubLogoAssetOverridePatch
{
    private static bool Prefix(ImageLoaderType type, string key, ref Sprite sprite, ref bool __result)
    {
        if (type != ImageLoaderType.TEAM) return true;
        var ownerId = ClubLogoImageLoaderPatch.NativeTeamId;
        if (!ClubLogo.TryGetByNativeKey(ownerId ?? key, ownerId != null, out var assigned)) return true;
        sprite = assigned!;
        __result = true;
        return false;
    }
}

[HarmonyPatch(typeof(SlotController), nameof(SlotController.LoadSlot))]
internal static class ClubLogoLoadPatch
{
    private static void Prefix() => ClubLogo.Invalidate();
}
