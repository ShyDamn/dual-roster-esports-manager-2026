using System.Text.Json;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NativeRootCollection = Il2CppSystem.Collections.Generic.IReadOnlyCollection<string>;
using NativeRoots = Il2CppSystem.Collections.Generic.List<string>;
using NativeReadOnlyRoots = Il2CppSystem.Collections.Generic.IReadOnlyList<string>;

namespace DualRoster.IdentityMedia;

internal static class WorkshopImageRecovery
{
    private const string GameWorkshopId = "2749950";
    private const string ImagePackId = "3789999343";
    private static ConfigEntry<bool>? _enabled;

    internal static bool Enabled => _enabled?.Value == true;
    internal static bool CacheAvailable => FindLocalImageRoot() != null;

    internal static void Initialize(ConfigFile config)
    {
        _enabled = config.Bind("Identity media", "Use cached Workshop portraits offline", false,
            "Read the locally downloaded Real images Workshop pack when native Workshop has not supplied it. Does not download files or override custom assets.");
    }

    internal static void Refresh()
    {
        if (Enabled) ApplyNativeRoots();
    }

    internal static void SetEnabled(bool enabled)
    {
        if (_enabled == null || enabled == Enabled) return;
        _enabled.Value = enabled;
        ApplyNativeRoots();
    }

    private static void ApplyNativeRoots()
    {
        try { WorkshopImageRoots.Apply(); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Native image roots did not refresh: {error.Message}"); }
    }

    internal static NativeReadOnlyRoots? WithConfiguredCache(NativeReadOnlyRoots? roots)
    {
        if (!Enabled || FindLocalImageRoot() is not { } cache) return roots;
        return WithImageRoot(roots, cache);
    }

    internal static NativeReadOnlyRoots WithImageRoot(NativeReadOnlyRoots? roots, string cache)
    {
        var count = RootCount(roots);
        for (var index = 0; index < count; index++)
        {
            var current = roots![index];
            if (!string.IsNullOrEmpty(current) && string.Equals(Path.TrimEndingDirectorySeparator(current), cache, StringComparison.OrdinalIgnoreCase)) return roots!;
        }

        var merged = new NativeRoots();
        for (var index = 0; index < count; index++) merged.Add(roots![index]);
        merged.Add(cache);
        return merged.Cast<NativeReadOnlyRoots>();
    }

    internal static int RootCount(NativeReadOnlyRoots? roots) => roots?.Cast<NativeRootCollection>().Count ?? 0;

    private static string? FindLocalImageRoot()
    {
        var cache = FindSteamCache(Paths.GameRootPath);
#if DUALROSTER_TESTING
        if (Plugin.TestMode &&
            Environment.GetEnvironmentVariable("DUALROSTER_MEDIA_ROOT") is { Length: > 0 } fixture)
            cache = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fixture));
#endif
        return cache != null && IsValidImageRoot(cache) ? cache : null;
    }

    private static string? FindSteamCache(string gamePath)
    {
        var common = new DirectoryInfo(gamePath).Parent;
        var steamapps = common?.Parent;
        if (!string.Equals(common?.Name, "common", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(steamapps?.Name, "steamapps", StringComparison.OrdinalIgnoreCase)) return null;
        return Path.Combine(steamapps!.FullName, "workshop", "content", GameWorkshopId, ImagePackId);
    }

    internal static bool IsValidImageRoot(string root)
    {
        if (!string.Equals(Path.GetFileName(root), ImagePackId, StringComparison.Ordinal) ||
            !Directory.Exists(Path.Combine(root, "Players")) || !Directory.Exists(Path.Combine(root, "Teams"))) return false;

        try
        {
            using var manifest = File.OpenRead(Path.Combine(root, "workshop.json"));
            if (manifest.Length is 0 or > 16_384) return false;
            using var doc = JsonDocument.Parse(manifest);
            var content = doc.RootElement;
            return content.ValueKind == JsonValueKind.Object &&
                content.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() == ImagePackId &&
                content.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.String && kind.GetString() == "Images";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }
}

[HarmonyPatch(typeof(CustomAssetOverride), nameof(CustomAssetOverride.SetExtraRoots))]
internal static class PreserveNativeImagePriorityPatch
{
    private static void Prefix(ref NativeReadOnlyRoots? __0) => __0 = WorkshopImageRecovery.WithConfiguredCache(__0);
}
