using System.Text.Json;

namespace DualRoster.Identity;

/// <summary>
/// A read-only presentation overlay. Keys are native entity IDs and are kept
/// separate by entity type; the map never writes into a career or database.
/// </summary>
public sealed class IdentityAliasMap
{
    public const int CurrentSchema = 1;
    public const int MaximumFileBytes = 1_048_576;

    private readonly Dictionary<string, TeamIdentityAlias> _teams;
    private readonly Dictionary<string, PlayerIdentityAlias> _players;

    private IdentityAliasMap(
        Dictionary<string, TeamIdentityAlias> teams,
        Dictionary<string, PlayerIdentityAlias> players)
    {
        _teams = teams;
        _players = players;
    }

    public static IdentityAliasMap Empty { get; } = new(
        new Dictionary<string, TeamIdentityAlias>(StringComparer.Ordinal),
        new Dictionary<string, PlayerIdentityAlias>(StringComparer.Ordinal));

    /// <summary>
    /// A small set of verified display aliases. Native identity fields are
    /// required as well as the ID so another database cannot inherit a label
    /// merely by reusing a short ID.
    /// </summary>
    public static IdentityAliasMap CreateBundled() => new(
        new Dictionary<string, TeamIdentityAlias>(StringComparer.Ordinal)
        {
            ["Siprit"] = new("Siprit", "Team Spirit", "Spirit", "Team Siprit", "Siprit")
        },
        new Dictionary<string, PlayerIdentityAlias>(StringComparer.Ordinal)
        {
            ["dnok"] = new("dnok", "donk", "Danil", "Kryshkovets", "dnok", "Darnii", "Krsykowets", new DateOnly(2007, 1, 25)),
            ["s1ho"] = new("s1ho", "sh1ro", "Dmitriy", "Sokolov", "s1ho", "Dmitror", "Sokloow", new DateOnly(2001, 7, 15)),
            ["maegrixx"] = new("maegrixx", "magixx", "Boris", "Vorobiev", "maegrixx", "Boriri", "Vroobyxev", new DateOnly(2003, 6, 3)),
            ["znot1x"] = new("znot1x", "zont1x", "Myroslav", "Plakhotia", "znot1x", "Myrxsolv", "Plkahotio", new DateOnly(2005, 7, 20))
        });

    public static IdentityAliasMap Parse(string json)
    {
        if (json is null) throw new InvalidDataException("Alias map is empty.");
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaximumFileBytes)
            throw new InvalidDataException("Alias map exceeds the 1 MiB limit.");

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 12 });
        var root = document.RootElement;
        RequireKind(root, JsonValueKind.Object, "root");
        EnsureUniqueProperties(root, "root");
        EnsureAllowedProperties(root, "root", "schema", "teams", "players");

        if (!root.TryGetProperty("schema", out var schema) ||
            schema.ValueKind != JsonValueKind.Number ||
            !schema.TryGetInt32(out var schemaNumber) ||
            schemaNumber != CurrentSchema)
            throw new InvalidDataException($"Alias map schema must be {CurrentSchema}.");

        if (!root.TryGetProperty("teams", out var teamsElement))
            throw new InvalidDataException("Alias map is missing teams.");
        if (!root.TryGetProperty("players", out var playersElement))
            throw new InvalidDataException("Alias map is missing players.");

        var teams = ParseTeams(teamsElement);
        var players = ParsePlayers(playersElement);
        return new IdentityAliasMap(teams, players);
    }

    public static IdentityAliasMap ReadFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) return Empty;
        if (info.Length > MaximumFileBytes)
            throw new InvalidDataException("Alias map exceeds the 1 MiB limit.");
        return Parse(File.ReadAllText(path));
    }

    /// <summary>Returns a new map where explicit user entries replace built-in entries with the same ID.</summary>
    public IdentityAliasMap WithOverrides(IdentityAliasMap overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        var teams = new Dictionary<string, TeamIdentityAlias>(_teams, StringComparer.Ordinal);
        foreach (var (id, alias) in overrides._teams) teams[id] = alias;
        var players = new Dictionary<string, PlayerIdentityAlias>(_players, StringComparer.Ordinal);
        foreach (var (id, alias) in overrides._players) players[id] = alias;
        return new IdentityAliasMap(teams, players);
    }

    public string GetTeamName(string? id, string nativeName) =>
        TryGetTeam(id, nativeName, null, out var alias) && alias.Name is not null ? alias.Name : nativeName;

    public string GetTeamDisplayName(string? id, string nativeName) =>
        TryGetTeam(id, nativeName, null, out var alias) ? alias.Name ?? alias.Nick ?? nativeName : nativeName;

    public string GetTeamDisplayName(string? id, string nativeName, string? nativeNick) =>
        TryGetTeam(id, nativeName, nativeNick, out var alias) ? alias.Name ?? alias.Nick ?? nativeName : nativeName;

    public string GetTeamNick(string? id, string nativeNick) =>
        TryGetTeam(id, null, nativeNick, out var alias) && alias.Nick is not null ? alias.Nick : nativeNick;

    public string GetTeamNick(string? id, string nativeNick, string? nativeName) =>
        TryGetTeam(id, nativeName, nativeNick, out var alias) && alias.Nick is not null ? alias.Nick : nativeNick;

    public string GetPlayerNick(string? id, string nativeNick) =>
        TryGetPlayer(id, nativeNick, null, null, null, out var alias) && alias.Nick is not null ? alias.Nick : nativeNick;

    public string GetPlayerNick(string? id, string nativeNick, string? nativeName, string? nativeSurname, DateOnly? nativeBirthDate) =>
        TryGetPlayer(id, nativeNick, nativeName, nativeSurname, nativeBirthDate, out var alias) && alias.Nick is not null ? alias.Nick : nativeNick;

    public string GetPlayerFullName(string? id, string nativeName) =>
        TryGetPlayer(id, null, null, null, null, out var alias) && alias.FullName is not null ? alias.FullName : nativeName;

    public string GetPlayerFullName(string? id, string nativeFallback, string nativeNick, string? nativeFirstName, string? nativeSurname, DateOnly? nativeBirthDate) =>
        TryGetPlayer(id, nativeNick, nativeFirstName, nativeSurname, nativeBirthDate, out var alias) && alias.FullName is not null ? alias.FullName : nativeFallback;

    public bool TryGetTeam(string? id, out TeamIdentityAlias alias)
        => TryGetTeam(id, null, null, out alias);

    private bool TryGetTeam(string? id, string? nativeName, string? nativeNick, out TeamIdentityAlias alias)
    {
        if (id is not null && _teams.TryGetValue(id, out alias!) && alias.MatchesNative(nativeName, nativeNick)) return true;
        alias = null!;
        return false;
    }

    public bool TryGetPlayer(string? id, out PlayerIdentityAlias alias)
        => TryGetPlayer(id, null, null, null, null, out alias);

    private bool TryGetPlayer(string? id, string? nativeNick, string? nativeName, string? nativeSurname, DateOnly? nativeBirthDate, out PlayerIdentityAlias alias)
    {
        if (id is not null && _players.TryGetValue(id, out alias!) && alias.MatchesNative(nativeNick, nativeName, nativeSurname, nativeBirthDate)) return true;
        alias = null!;
        return false;
    }

    private static Dictionary<string, TeamIdentityAlias> ParseTeams(JsonElement element)
    {
        RequireKind(element, JsonValueKind.Array, "teams");
        var result = new Dictionary<string, TeamIdentityAlias>(StringComparer.Ordinal);
        foreach (var item in element.EnumerateArray())
        {
            RequireKind(item, JsonValueKind.Object, "team entry");
            EnsureUniqueProperties(item, "team entry");
            EnsureAllowedProperties(item, "team entry", "id", "name", "nick");
            var id = RequiredText(item, "id", "team ID", 256);
            var alias = new TeamIdentityAlias(
                id,
                OptionalText(item, "name", "team name", 128),
                OptionalText(item, "nick", "team nickname", 64));
            RequireAtLeastOneAlias(alias.Name, alias.Nick, id);
            if (!result.TryAdd(id, alias))
                throw new InvalidDataException($"Duplicate team ID: {id}");
        }
        return result;
    }

    private static Dictionary<string, PlayerIdentityAlias> ParsePlayers(JsonElement element)
    {
        RequireKind(element, JsonValueKind.Array, "players");
        var result = new Dictionary<string, PlayerIdentityAlias>(StringComparer.Ordinal);
        foreach (var item in element.EnumerateArray())
        {
            RequireKind(item, JsonValueKind.Object, "player entry");
            EnsureUniqueProperties(item, "player entry");
            EnsureAllowedProperties(item, "player entry", "id", "nick", "name", "surname");
            var id = RequiredText(item, "id", "player ID", 256);
            var alias = new PlayerIdentityAlias(
                id,
                OptionalText(item, "nick", "player nickname", 64),
                OptionalText(item, "name", "player first name", 64),
                OptionalText(item, "surname", "player surname", 64));
            RequireAtLeastOneAlias(alias.Nick, alias.Name, alias.Surname, id);
            if ((alias.Name is null) != (alias.Surname is null))
                throw new InvalidDataException($"Player {id} must provide both name and surname.");
            if (!result.TryAdd(id, alias))
                throw new InvalidDataException($"Duplicate player ID: {id}");
        }
        return result;
    }

    private static string RequiredText(JsonElement entry, string property, string label, int maxLength)
    {
        if (!entry.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"Alias map entry is missing {label}.");
        var text = value.GetString();
        if (string.IsNullOrWhiteSpace(text) || text.Length > maxLength || text != text.Trim() || HasControl(text))
            throw new InvalidDataException($"Invalid {label}.");
        return text;
    }

    private static string? OptionalText(JsonElement entry, string property, string label, int maxLength)
    {
        if (!entry.TryGetProperty(property, out var value)) return null;
        if (value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"Invalid {label}.");
        var text = value.GetString();
        if (string.IsNullOrWhiteSpace(text) || text.Length > maxLength || text != text.Trim() || HasControl(text))
            throw new InvalidDataException($"Invalid {label}.");
        return text;
    }

    private static void RequireKind(JsonElement value, JsonValueKind expected, string label)
    {
        if (value.ValueKind != expected) throw new InvalidDataException($"Invalid {label}.");
    }

    private static void EnsureUniqueProperties(JsonElement value, string label)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
            if (!names.Add(property.Name))
                throw new InvalidDataException($"Duplicate property {property.Name} in {label}.");
    }

    private static void EnsureAllowedProperties(JsonElement value, string label, params string[] allowed)
    {
        var set = new HashSet<string>(allowed, StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
            if (!set.Contains(property.Name))
                throw new InvalidDataException($"Unknown property {property.Name} in {label}.");
    }

    private static void RequireAtLeastOneAlias(string? first, string? second, string id)
    {
        if (first is null && second is null) throw new InvalidDataException($"Entry {id} has no display alias.");
    }

    private static void RequireAtLeastOneAlias(string? first, string? second, string? third, string id)
    {
        if (first is null && second is null && third is null)
            throw new InvalidDataException($"Entry {id} has no display alias.");
    }

    private static bool HasControl(string text) => text.Any(char.IsControl);
}

public sealed record TeamIdentityAlias(string Id, string? Name, string? Nick, string? ExpectedNativeName = null, string? ExpectedNativeNick = null)
{
    internal bool MatchesNative(string? nativeName, string? nativeNick) =>
        (ExpectedNativeName is null || string.Equals(ExpectedNativeName, nativeName, StringComparison.Ordinal)) &&
        (ExpectedNativeNick is null || string.Equals(ExpectedNativeNick, nativeNick, StringComparison.Ordinal));
}

public sealed record PlayerIdentityAlias(
    string Id,
    string? Nick,
    string? Name,
    string? Surname,
    string? ExpectedNativeNick = null,
    string? ExpectedNativeName = null,
    string? ExpectedNativeSurname = null,
    DateOnly? ExpectedBirthDate = null)
{
    public string? FullName => Name is null || Surname is null ? null : $"{Name} {Surname}";

    internal bool MatchesNative(string? nativeNick, string? nativeName, string? nativeSurname, DateOnly? nativeBirthDate) =>
        (ExpectedNativeNick is null || string.Equals(ExpectedNativeNick, nativeNick, StringComparison.Ordinal)) &&
        (ExpectedNativeName is null || string.Equals(ExpectedNativeName, nativeName, StringComparison.Ordinal)) &&
        (ExpectedNativeSurname is null || string.Equals(ExpectedNativeSurname, nativeSurname, StringComparison.Ordinal)) &&
        (ExpectedBirthDate is null || ExpectedBirthDate == nativeBirthDate);
}
