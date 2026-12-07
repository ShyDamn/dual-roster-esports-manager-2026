using DualRoster.Shared;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SimpleFileBrowser;
using UnityEngine;

namespace DualRoster.ClubBranding;

internal static class ClubLogo
{
    private static string? _cachedPath;
    private static ClubLogoImage? _image;
    private static ClubLogoKeys? _ownerKeys;
    private static HashSet<string>? _aliases;

    internal static void Choose(Action<ClubLogoDraft?, string?> onResult)
    {
        if (FileBrowser.IsOpen) return;
        FileBrowser.SetFilters(false, ".png");
        FileBrowser.SetDefaultFilter(".png");
        var shown = FileBrowser.ShowLoadDialog(
            (FileBrowser.OnSuccess)(Action<Il2CppStringArray>)(paths =>
            {
                if (paths == null || paths.Length != 1)
                {
                    onResult(null, null);
                    return;
                }
                TryStage(paths[0], out var draft, out var error);
                onResult(draft, error);
            }),
            (FileBrowser.OnCancel)(Action)(() => onResult(null, null)),
            FileBrowser.PickMode.Files, title: UiText.T("Выбрать эмблему клуба", "Choose club logo"),
            loadButtonText: UiText.T("Выбрать", "Choose"));
        if (!shown) onResult(null, ImportError());
    }

    internal static bool TryStage(string path, out ClubLogoDraft? draft, out string? error)
    {
        draft = null;
        error = null;
        try
        {
            if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) ||
                path.StartsWith(@"\\", StringComparison.Ordinal) ||
                !string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase) ||
                ClubLogoFile.Read(path) is not { } png)
            {
                error = ImportError();
                return false;
            }
            draft = new ClubLogoDraft(png, ClubLogoImage.Decode(png));
            return true;
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or Il2CppException)
        {
            error = ImportError();
            return false;
        }
    }

    internal static bool TryGet(DataTeam team, out Sprite? sprite)
    {
        sprite = null;
        if (CareerPath(team) is not { } path) return false;
        if (_cachedPath != path) Load(path);
        sprite = _image?.Sprite;
        return sprite != null;
    }

    internal static bool TryGetByNativeKey(string? key, bool isTeamId, out Sprite? sprite)
    {
        sprite = null;
        var owner = GlobalValues.DataTeam;
        if (string.IsNullOrEmpty(key) || owner == null || !TryGet(owner, out var logo) ||
            !MatchesKey(owner, key, isTeamId)) return false;
        sprite = logo;
        return true;
    }

    internal static bool TryApply(DataTeam team, ClubLogoDraft draft, out string? error)
    {
        if (draft.Data is { } data) return TryWrite(team, data, out error);
        error = ImportError();
        return false;
    }

    internal static bool TryReset(DataTeam team, out string? error) => TryWrite(team, null, out error);

    internal static bool TryCapture(DataTeam team, out ClubLogoSnapshot? previous, out string? error)
    {
        previous = null;
        error = SaveError();
        if (CareerPath(team) is not { } path) return false;
        try
        {
            previous = new ClubLogoSnapshot(path, ClubLogoFile.Read(path));
            error = null;
            return true;
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Plugin.Logger.LogWarning("Could not capture the saved club logo.");
            return false;
        }
    }

    internal static bool TryRestore(DataTeam team, ClubLogoSnapshot previous, out string? error)
    {
        if (previous.Path == CareerPath(team)) return TryWrite(team, previous.Data, out error);
        error = SaveError();
        return false;
    }

    private static bool TryWrite(DataTeam team, ClubLogoPng? data, out string? error)
    {
        error = SaveError();
        if (CareerPath(team) is not { } path) return false;
        ClubLogoImage? replacement = null;
        try
        {
            if (data != null) replacement = ClubLogoImage.Decode(data);
            ClubLogoFile.Write(path, data?.Bytes);
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException or Il2CppException)
        {
            replacement?.Dispose();
            Plugin.Logger.LogWarning("Could not save the club logo.");
            return false;
        }
        var previous = _image;
        SetCache(path, replacement);
        RefreshVisibleLogos(team);
        previous?.Dispose();
        error = null;
        return true;
    }

    private static void Load(string path)
    {
        var previous = _image;
        SetCache(path, null);
        previous?.Dispose();
        try
        {
            if (ClubLogoFile.Read(path) is { } saved) _image = ClubLogoImage.Decode(saved);
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException or Il2CppException)
        {
            Plugin.Logger.LogWarning("Could not load the saved club logo.");
        }
    }

    internal static void Invalidate()
    {
        var previous = _image;
        SetCache(null, null);
        previous?.Dispose();
    }

    private static void SetCache(string? path, ClubLogoImage? image)
    {
        _cachedPath = path;
        _image = image;
        _ownerKeys = null;
        _aliases = null;
    }

    private static string? CareerPath(DataTeam team) =>
        team?.Id is { Length: > 0 } id && id == GlobalValues.DataTeam?.Id
            ? ClubLogoFile.CareerPath(MessagePackStorage.PATH, SlotController.CurrentSlot, GlobalValues.WorldSeed, id)
            : null;

    private static ClubLogoKeys Keys(DataTeam team) => new(team.Id, team.Name, team.Nick, team.LogoKey);

    private static bool MatchesKey(DataTeam owner, string key, bool isTeamId)
    {
        if (isTeamId && key == owner.Id) return true;
        var keys = Keys(owner);
        if (_ownerKeys != keys)
        {
            var teams = DataTeams.List;
            var candidates = new List<ClubLogoKeys>();
            if (teams != null)
            {
                var count = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
                for (var index = 0; index < count; index++)
                    if (teams[index] is { } team) candidates.Add(Keys(team));
            }
            _aliases = keys.UniqueFallbacks(candidates);
            _ownerKeys = keys;
        }
        return _aliases?.Contains(key) == true;
    }

    private static void RefreshVisibleLogos(DataTeam owner)
    {
        try
        {
            foreach (var loader in Resources.FindObjectsOfTypeAll<ImageLoader>())
            {
                var key = loader._lastId;
                if (loader._lastType == ImageLoaderType.TEAM && !string.IsNullOrEmpty(key) &&
                    loader.gameObject.activeInHierarchy && MatchesKey(owner, key, true))
                    loader.Init(key, ImageLoaderType.TEAM, true);
            }
        }
        catch (Exception problem)
        {
            Plugin.Logger.LogWarning($"Could not refresh the visible club logos ({problem.GetType().Name}).");
        }
    }

    private static string ImportError() => UiText.T(
        "Выберите корректный PNG размером до 2048 × 2048 и 8 МБ.",
        "Choose a valid PNG up to 2048 × 2048 and 8 MB.");

    private static string SaveError() =>
        UiText.T("Не удалось сохранить эмблему клуба.", "The club logo could not be saved.");
}
