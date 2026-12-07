using DualRoster.Identity;
using DualRoster.ClubBranding;

namespace DualRoster.IdentityMessaging;

/// <summary>Builds unique display substitutions only from guarded identities in the loaded native database.</summary>
internal static class IdentityMessageCatalog
{
    private static CachedCatalog? _cached;

    internal static IdentityNameRewriter Current
    {
        get
        {
            var teams = DataTeams.List;
            var players = DataPlayers.List;
            var teamCount = CountTeams(teams);
            var playerCount = CountPlayers(players);
            var key = new CatalogKey(
                teams?.Pointer ?? IntPtr.Zero, teamCount, TeamEdges(teams, teamCount),
                players?.Pointer ?? IntPtr.Zero, playerCount, PlayerEdges(players, playerCount), GlobalValues.TeamId ?? string.Empty);
            if (_cached is { } cached && cached.Key == key) return cached.Rewriter;

            var aliases = new List<IdentityTextAlias>(key.TeamCount * 2 + key.PlayerCount * 2);
            AddTeamAliases(teams, key.TeamCount, aliases);
            AddPlayerAliases(players, key.PlayerCount, aliases);
            AddCareerNameHistory(aliases);
            var rewriter = IdentityNameRewriter.Create(aliases);
            _cached = new CachedCatalog(key, rewriter);
            return rewriter;
        }
    }

    internal static void Invalidate() => _cached = null;

    private static int CountTeams(Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam>? teams) => teams == null
        ? 0
        : teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;

    private static int CountPlayers(Il2CppSystem.Collections.Generic.IReadOnlyList<DataPlayer>? players) => players == null
        ? 0
        : players.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;

    private static string TeamEdges(Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam>? teams, int count) => count == 0 || teams == null
        ? string.Empty
        : $"{teams[0]?.Id}|{teams[0]?.Name}|{teams[count - 1]?.Id}|{teams[count - 1]?.Name}";

    private static string PlayerEdges(Il2CppSystem.Collections.Generic.IReadOnlyList<DataPlayer>? players, int count) => count == 0 || players == null
        ? string.Empty
        : $"{players[0]?.Id}|{players[0]?.Nick}|{players[count - 1]?.Id}|{players[count - 1]?.Nick}";

    private static void AddTeamAliases(
        Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam>? teams,
        int count,
        ICollection<IdentityTextAlias> aliases)
    {
        if (teams == null) return;
        for (var index = 0; index < count; index++)
        {
            var team = teams[index];
            if (team == null) continue;
            if (ClubNames.SavedIdentity(team) is { } chosen)
            {
                aliases.Add(new IdentityTextAlias(chosen.FullName, chosen.FullName, IsCustom: true));
                aliases.Add(new IdentityTextAlias(chosen.ShortName, chosen.ShortName, IsCustom: true));
                continue;
            }
            var custom = team.IsCustomOrg;
            var name = team.Name ?? string.Empty;
            var nick = team.Nick ?? string.Empty;
            aliases.Add(new IdentityTextAlias(name, IdentityAliasRuntime.TeamDisplayName(team, name), custom));
            aliases.Add(new IdentityTextAlias(nick, IdentityAliasRuntime.TeamNick(team, nick), custom));
        }
    }

    private static void AddCareerNameHistory(List<IdentityTextAlias> aliases)
    {
        if (GlobalValues.DataTeam is not { } club || ClubNames.SavedIdentity(club) is not { } chosen ||
            chosen.PreviousFullNames.Length == 0) return;
        var existing = aliases.SelectMany(alias => new[] { alias.NativeText, alias.DisplayText })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var previous in chosen.PreviousFullNames)
            if (!existing.Contains(previous)) aliases.Add(new IdentityTextAlias(previous, chosen.FullName));
    }

    private static void AddPlayerAliases(
        Il2CppSystem.Collections.Generic.IReadOnlyList<DataPlayer>? players,
        int count,
        ICollection<IdentityTextAlias> aliases)
    {
        if (players == null) return;
        for (var index = 0; index < count; index++)
        {
            var player = players[index];
            if (player == null) continue;
            var nativeFullName = string.Join(" ", new[] { player.Name, player.Surname }.Where(value => !string.IsNullOrWhiteSpace(value)));
            var nick = player.Nick ?? string.Empty;
            aliases.Add(new IdentityTextAlias(nick, IdentityAliasRuntime.PlayerNick(player, nick)));
            aliases.Add(new IdentityTextAlias(nativeFullName, IdentityAliasRuntime.PlayerFullName(player, nativeFullName)));
        }
    }

    private readonly record struct CatalogKey(
        IntPtr TeamList,
        int TeamCount,
        string TeamEdges,
        IntPtr PlayerList,
        int PlayerCount,
        string PlayerEdges,
        string UserTeamId);
    private sealed record CachedCatalog(CatalogKey Key, IdentityNameRewriter Rewriter);
}
