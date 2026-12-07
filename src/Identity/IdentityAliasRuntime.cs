using BepInEx;
using DualRoster.ClubBranding;

namespace DualRoster.Identity;

internal static class IdentityAliasRuntime
{
    internal const string FileName = "DualRoster.IdentityAliases.json";

    private static readonly object Gate = new();
    private static IdentityAliasMap? _map;
    private static bool _loaded;

    internal static IdentityAliasMap Map
    {
        get
        {
            if (_loaded) return _map ?? IdentityAliasMap.CreateBundled();
            lock (Gate)
            {
                if (_loaded) return _map ?? IdentityAliasMap.CreateBundled();
                LoadOnce();
                return _map ?? IdentityAliasMap.CreateBundled();
            }
        }
    }

    /// <summary>Safe nickname lookup for screens that have the native player object.</summary>
    internal static string PlayerNick(DataPlayer? player, string? fallback = null)
    {
        if (player is null) return fallback ?? string.Empty;
        var nativeNick = player.Nick ?? fallback ?? string.Empty;
        return Map.GetPlayerNick(
            player.Id,
            nativeNick,
            player.Name,
            player.Surname,
            new DateOnly(player.BirthDate.Year, player.BirthDate.Month, player.BirthDate.Day));
    }

    /// <summary>Safe full-name lookup for screens that have the native player object.</summary>
    internal static string PlayerFullName(DataPlayer? player, string? fallback = null)
    {
        if (player is null) return fallback ?? string.Empty;
        var nativeFullName = string.Join(" ", new[] { player.Name, player.Surname }.Where(value => !string.IsNullOrWhiteSpace(value)));
        if (nativeFullName.Length == 0) nativeFullName = fallback ?? string.Empty;
        return Map.GetPlayerFullName(
            player.Id,
            nativeFullName,
            player.Nick,
            player.Name,
            player.Surname,
            new DateOnly(player.BirthDate.Year, player.BirthDate.Month, player.BirthDate.Day));
    }

    /// <summary>Safe team-name lookup for screens that have the native team object.</summary>
    internal static string TeamDisplayName(DataTeam? team, string? fallback = null)
    {
        if (team is null) return fallback ?? string.Empty;
        if (ClubNames.SavedIdentity(team) is { } chosen) return chosen.FullName;
        var nativeName = team.Name ?? fallback ?? string.Empty;
        return Map.GetTeamDisplayName(team.Id, nativeName, team.Nick);
    }

    internal static string TeamNick(DataTeam? team, string? fallback = null)
    {
        if (team is null) return fallback ?? string.Empty;
        if (ClubNames.SavedIdentity(team) is { } chosen) return chosen.ShortName;
        return Map.GetTeamNick(team.Id, team.Nick ?? fallback ?? string.Empty, team.Name);
    }

    private static void LoadOnce()
    {
        var path = Path.Combine(Paths.ConfigPath, FileName);
        var bundled = IdentityAliasMap.CreateBundled();
        try
        {
            var userMap = IdentityAliasMap.ReadFile(path);
            _map = bundled.WithOverrides(userMap);
            if (File.Exists(path))
                Plugin.Logger.LogInfo($"Bundled verified identity aliases loaded; user aliases override matching IDs from {path}.");
            else
                Plugin.Logger.LogInfo("Bundled verified identity aliases loaded. Optional user JSON aliases can override matching IDs.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            _map = bundled;
            Plugin.Logger.LogWarning($"User identity alias import ignored; bundled aliases remain active. {error.Message}");
        }
        finally
        {
            _loaded = true;
        }
    }
}
