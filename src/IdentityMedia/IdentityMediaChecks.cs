#if DUALROSTER_TESTING
using System.Buffers.Binary;
using DualRoster.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.IdentityMedia;

/// <summary>Runs real sprite lookups in an isolated career, with no copying into the live image folders.</summary>
internal static class IdentityMediaChecks
{
    internal static void CaptureNewPortrait()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Use a marked test career.");
        var playerId = Environment.GetEnvironmentVariable("DUALROSTER_NEW_PORTRAIT_PLAYER") ?? "Snappi";
        var player = DataPlayers.Get(playerId) ?? throw new InvalidOperationException($"The audited player record {playerId} is unavailable.");
        var root = Environment.GetEnvironmentVariable("DUALROSTER_NEW_PORTRAIT_ROOT") ?? throw new InvalidOperationException("Set the staged image root.");
        CustomAssetOverride.SetRootForTesting(root);
        ImageLoader.RecordedSprites?.Clear();
        if (Environment.GetEnvironmentVariable("DUALROSTER_VERIFY_PORTRAIT_BATCH") == "1")
            VerifyPortraitBatch(root);
        FeatureChecks.Check(TryPortrait(player, out var original) && SpriteSize(original) == PngSize(Path.Combine(root, "Players", player.Id + ".png")),
            "the native lookup loads the newly archived original portrait by player ID");
        var navigation = MainWindows.Instance ?? throw new InvalidOperationException("The native career window is unavailable.");
        navigation.ClickPlayer(player.Id);
        var profile = UnityEngine.Object.FindObjectOfType<PlayerOverview>();
        var avatar = profile?._avatar;
        FeatureChecks.Check(profile?._player?.Id == player.Id && avatar != null && !avatar.loadedDefault && avatar._logo?.sprite != null,
            $"the native player card displays a real custom portrait for {playerId}");
        var verifyChelleos = playerId == "cheleloi";
        if (verifyChelleos)
        {
            FeatureChecks.Check(profile!._biography.text.StartsWith("Michael Hawkins (chelleos)", StringComparison.Ordinal),
                "the native biography displays the confirmed full player name and nickname");
        }
        UiPreviewChecks.Begin(verifyChelleos ? VerifyComparisonNickname : null);
        Plugin.Logger.LogInfo("NATIVE NEW PORTRAIT CHECKS PASSED");
    }

    private static void VerifyComparisonNickname()
    {
        var labels = UnityEngine.Object.FindObjectsOfType<ComparisonLineView>()
            .Where(row => row.gameObject.activeInHierarchy).Select(row => row._name?.text).ToArray();
        FeatureChecks.Check(labels.Contains("chelleos") && !labels.Contains("cheleloi"),
            $"the native comparison chart displays the confirmed player nickname (seen: {string.Join(", ", labels)})");
    }

    private static void VerifyPortraitBatch(string root)
    {
        var files = Directory.GetFiles(Path.Combine(root, "Players"), "*.png");
        FeatureChecks.Check(files.Length > 0, "there are staged portraits to check");
        foreach (var path in files)
        {
            var id = Path.GetFileNameWithoutExtension(path);
            var player = DataPlayers.Get(id);
            FeatureChecks.Check(player != null && TryPortrait(player, out var sprite) && SpriteSize(sprite) == PngSize(path),
                $"native lookup renders the staged portrait by ID {id}");
        }
        Plugin.Logger.LogInfo($"NATIVE PORTRAIT BATCH CHECKS PASSED: count={files.Length}");
    }

    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode, "media lookup check uses an isolated game session");
        var player = DataPlayers.Get("dnok");
        var team = DataTeams.Get("Siprit");
        FeatureChecks.Check(player != null && team != null, "the native Team Spirit and donk IDs are still present");

        var requestedRoot = Environment.GetEnvironmentVariable("DUALROSTER_MEDIA_ROOT");
        if (string.IsNullOrWhiteSpace(requestedRoot)) throw new InvalidOperationException("The isolated media check requires a test image cache.");
        var sampleMediaRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(requestedRoot));
        FeatureChecks.Check(WorkshopImageRecovery.CacheAvailable, "the sample is the installed Workshop image pack");
        CheckRootOrder(sampleMediaRoot);

        var initiallyEnabled = WorkshopImageRecovery.Enabled;
        try
        {
            WorkshopImageRecovery.SetEnabled(false);
            var kitCount = WorkshopRegistry.Kits.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<WorkshopItemInfo>>().Count;
            var naturalPortrait = TryPortrait(player!, out _);
            var naturalCrest = TryCrest(team!, out _);
            Plugin.Logger.LogInfo($"MEDIA ROOTS: nativeImages={WorkshopImageRecovery.RootCount(WorkshopRegistry.GetImageRoots())}; nativeKitSets={kitCount}; nativePortrait={naturalPortrait}; nativeCrest={naturalCrest}");

            WorkshopImageRecovery.SetEnabled(true);
            FeatureChecks.Check(WorkshopImageRecovery.Enabled, "the player can turn on offline Workshop portraits");
            FeatureChecks.Check(TryPortrait(player!, out var realPortrait) && realPortrait.texture.width > 25 && realPortrait.texture.height > 25,
                "the native image loader resolves the real donk portrait by the stable player ID");
            FeatureChecks.Check(TryCrest(team!, out var realCrest) && realCrest.texture.width > 25 && realCrest.texture.height > 25,
                "the native image loader resolves the real Team Spirit crest by the stock team name");
            if (!naturalPortrait)
                FeatureChecks.Check(SpriteSize(realPortrait) == PngSize(Path.Combine(sampleMediaRoot, "Players", player!.Id + ".png")),
                    "the native portrait texture matches the dimensions in the installed original PNG");
            Plugin.Logger.LogInfo($"MEDIA SPRITES: donk={realPortrait.texture.width}x{realPortrait.texture.height}; Spirit={realCrest.texture.width}x{realCrest.texture.height}");

            WorkshopImageRecovery.SetEnabled(false);
            FeatureChecks.Check(!WorkshopImageRecovery.Enabled && TryPortrait(player!, out _) == naturalPortrait && TryCrest(team!, out _) == naturalCrest,
                "turning off the fallback brings back the original native lookup results");

            CheckOptionalOfficialPortraits();
        }
        finally
        {
            WorkshopImageRecovery.SetEnabled(initiallyEnabled);
        }
        Plugin.Logger.LogInfo("IDENTITY MEDIA CHECKS PASSED");
    }

    private static void CheckOptionalOfficialPortraits()
    {
        var path = Environment.GetEnvironmentVariable("DUALROSTER_OFFICIAL_PORTRAIT_ROOT");
        if (string.IsNullOrWhiteSpace(path)) return;
        var officialRoot = Path.GetFullPath(path);
        var oldRoot = CustomAssetOverride.Root;
        try
        {
            CustomAssetOverride.SetRootForTesting(officialRoot);
            CustomAssetOverride.SetExtraRoots(new Il2CppSystem.Collections.Generic.List<string>()
                .Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<string>>());
            ImageLoader.RecordedSprites?.Clear();
            foreach (var id in new[] { "qodk", "yoqiu", "FAEY", "MahRa", "zciszyee" })
            {
                var player = DataPlayers.Get(id);
                FeatureChecks.Check(player != null && player.TeamId == "NAWA Junior", $"official NAVI Junior portrait has a matching game player ID {id}");
                FeatureChecks.Check(PngSize(Path.Combine(officialRoot, "Players", id + ".png")) == (290, 290) &&
                    RenderedSize(id, ImageLoaderType.PLAYER) == (290, 290), $"native ImageLoader displays the staged official NAVI Junior portrait for {id}");
            }
        }
        finally
        {
            CustomAssetOverride.SetRootForTesting(oldRoot);
            WorkshopImageRoots.Apply();
        }
    }

    private static (int Width, int Height) RenderedSize(string id, ImageLoaderType type)
    {
        var fixture = NativeUi.Rect("DualRosterMediaRenderFixture", null);
        fixture.SetActive(false);
        try
        {
            var image = fixture.AddComponent<Image>();
            var loader = fixture.AddComponent<ImageLoader>();
            loader._logo = image;
            fixture.SetActive(true);
            loader.Init(id, type, false);
            var texture = image.sprite != null ? image.sprite.texture : null;
            var size = texture == null ? default : (texture.width, texture.height);
            Plugin.Logger.LogInfo($"MEDIA NATIVE RENDER: id={id}; type={type}; default={loader.loadedDefault}; size={size}");
            return size;
        }
        finally
        {
            UnityEngine.Object.Destroy(fixture);
        }
    }

    private static void CheckRootOrder(string cache)
    {
        var nativeRoots = new Il2CppSystem.Collections.Generic.List<string>();
        nativeRoots.Add(Path.GetDirectoryName(cache) ?? throw new InvalidDataException("The test image cache has no parent folder."));
        var prior = nativeRoots.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<string>>();
        var merged = WorkshopImageRecovery.WithImageRoot(prior, cache);
        FeatureChecks.Check(WorkshopImageRecovery.RootCount(merged) == 2 && merged[0] == prior[0] && merged[1] == cache &&
            WorkshopImageRecovery.RootCount(WorkshopImageRecovery.WithImageRoot(merged, cache)) == 2,
            "the local cache is appended after native image roots without registering it a second time");
    }

    private static bool TryPortrait(DataPlayer player, out Sprite sprite) =>
        CustomAssetOverride.TryLoadOverride(ImageLoaderType.PLAYER, player.Id, player.Nick, null, out sprite) && sprite != null;

    private static bool TryCrest(DataTeam team, out Sprite sprite) =>
        CustomAssetOverride.TryLoadOverride(ImageLoaderType.TEAM, team.Name, null, null, out sprite) && sprite != null;

    private static (int Width, int Height) SpriteSize(Sprite sprite) => (sprite.texture.width, sprite.texture.height);

    private static (int Width, int Height) PngSize(string path)
    {
        using var file = File.OpenRead(path);
        Span<byte> header = stackalloc byte[24];
        var bytesRead = 0;
        while (bytesRead < header.Length)
        {
            var read = file.Read(header[bytesRead..]);
            if (read == 0) throw new InvalidDataException("The test portrait has an incomplete PNG header.");
            bytesRead += read;
        }
        return (BinaryPrimitives.ReadInt32BigEndian(header[16..20]), BinaryPrimitives.ReadInt32BigEndian(header[20..24]));
    }
}
#endif
