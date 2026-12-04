#if DUALROSTER_TESTING
namespace DualRoster.IdentityMedia;

internal static class LocalKitChecks
{
    internal static void Run(bool preview)
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("The local kit check needs a marked test career.");
        var path = Environment.GetEnvironmentVariable("DUALROSTER_LOCAL_KIT_FILE") ??
            throw new InvalidOperationException("The kit fixture is missing.");
        var valid = WorkshopKitSet.TryParse(File.ReadAllText(path), out var set, out var error);
        FeatureChecks.Check(valid && set.kits.Count == 1, $"the native jersey importer validates one official-photo kit: {error}");
        var entry = set.kits[0];
        var team = GlobalValues.DataTeam;
        FeatureChecks.Check(team.Id == entry.teamId && entry.garmentId == "v_neck", "the jersey targets the exact native Team Spirit ID and V-neck model");
        var folder = Path.GetDirectoryName(path)!;
        var layers = new[] { entry.image, entry.imageBack, entry.imageSleeveA, entry.imageSleeveB }
            .Select(file => Path.Combine(folder, file)).ToArray();
        foreach (var file in layers)
        {
            var png = CustomAssetOverride.GetOrLoadTexture(file);
            FeatureChecks.Check(png != null && png.width is > 25 and <= 2048 && png.height is > 25 and <= 2048,
                $"the native image loader decodes {Path.GetFileName(file)}");
        }
        var kit = WorkshopKitSet.ToKit(entry, layers[0], layers[1], layers[2], layers[3]);
        FeatureChecks.Check(kit.CustomImage == layers[0] && kit.BackImage == layers[1] && kit.SleeveAImage == layers[2] && kit.SleeveBImage == layers[3],
            "the native kit model retains front, back and both sleeve images");
        var setName = Path.GetFileNameWithoutExtension(path);
        Plugin.Logger.LogInfo($"NATIVE KIT LOCAL ROOT: {WorkshopKitSetAuthoring.Root}; example={WorkshopKitSetAuthoring.FileFor(setName)}");
        if (preview) Preview(team, setName, entry.name);
        else Plugin.Logger.LogInfo("NATIVE LOCAL KIT CHECKS PASSED");
    }

    private static void Preview(DataTeam team, string setName, string kitName)
    {
        var nativeTextureRoot = TextureStorage.PATH;
        var fixtureTextureRoot = Path.Combine(MessagePackStorage.PATH, ".kit-preview-textures");
        var originalKit = team.Kit?.Pointer;
        Directory.CreateDirectory(fixtureTextureRoot);
        TextureStorage.PATH = fixtureTextureRoot;
        var navigation = MainWindows.Instance ?? throw new InvalidOperationException("The career navigator is missing.");
        navigation.SwitchWindows("organization", team.Id, false);
        var organization = UnityEngine.Object.FindObjectOfType<OrganizationWindow>() ??
            throw new InvalidOperationException("The native club page did not open.");
        organization.OpenKitEditor();
        var editor = UnityEngine.Object.FindObjectOfType<KitEditorWindow>() ??
            throw new InvalidOperationException("The native kit editor did not open.");
        FeatureChecks.Check(new[] { navigation._nameWindow?.text, navigation._twoNameWindow?.text }.Any(
            text => Identity.IdentityCaptionAlias.HasNickSuffix(text, "Team Spirit")),
            "the kit editor title displays the verified club name");
        editor.OnTab(5);
        editor.OnWorkshopOpenSet(Path.GetFileName(WorkshopKitSetAuthoring.FolderFor(setName)));
        editor.OnWorkshopTryMine(kitName);
        if (Environment.GetEnvironmentVariable("DUALROSTER_LOCAL_KIT_SIDE") == "back") editor.OnSide(1);
        LogLayout(editor._shirt.Layout);

        var draft = editor._draft.Kit;
        var images = new[] { draft.CustomImage, draft.BackImage, draft.SleeveAImage, draft.SleeveBImage };
        FeatureChecks.Check(draft.GarmentId == "v_neck" && images.All(key => key.StartsWith("kit_", StringComparison.Ordinal) &&
                                TextureStorage.GetOrLoadPersistentTexture(key) != null),
            "the editor loads all four images from the local Team Spirit preset into its 3D draft");
        FeatureChecks.Check(Directory.GetFiles(fixtureTextureRoot).Length == 4 && team.Kit?.Pointer == originalKit,
            "the editor writes only isolated draft textures and preserves the career jersey");
        UiPreviewChecks.Begin(() =>
        {
            editor.OnCancel();
            TextureStorage.PATH = nativeTextureRoot;
            FeatureChecks.Check(Directory.GetFiles(fixtureTextureRoot).Length == 0 && team.Kit?.Pointer == originalKit,
                "closing the editor clears the four temporary textures and preserves the career jersey");
            Plugin.Logger.LogInfo("NATIVE LOCAL KIT PREVIEW CHECKS PASSED");
        });
    }

    private static void LogLayout(KitGarmentLayout layout)
    {
        foreach (var island in layout.Islands)
            Plugin.Logger.LogInfo(FormattableString.Invariant($"KIT ISLAND {island.Index}: zone={island.Zone}; side={island.Side}; uv={island.Uv.x},{island.Uv.y},{island.Uv.width},{island.Uv.height}; up={island.UpAngleDeg}"));
        foreach (var kind in new[] { 3, 4, 5, 6 })
        {
            var anchor = KitLayout.PictureAnchor(layout, kind);
            Plugin.Logger.LogInfo(FormattableString.Invariant($"KIT ANCHOR {kind}: island={anchor.Island}; u={anchor.U}; v={anchor.V}; size={anchor.Size}; rotation={anchor.RotationDeg}"));
        }
    }
}
#endif
