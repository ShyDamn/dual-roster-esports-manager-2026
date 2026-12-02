#if DUALROSTER_TESTING
namespace DualRoster.Identity;

internal static class IdentityDataChecks
{
    internal static void Verify()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Use a marked isolated test save.");
        var team = DataTeams.Get("Fsae");
        FeatureChecks.Check(team != null && team.Name == "Fsae Clan" && IdentityAliasRuntime.TeamDisplayName(team) == "FaZe Clan",
            "an existing career shows FaZe Clan with its saved team and ID intact");
        var expected = new Dictionary<string, string>
        {
            ["frozna"] = "frozen", ["Twsitsz"] = "Twistzz", ["JBOEKSN"] = "JBOEN",
            ["Nayityu"] = "Neityu", ["jcopb"] = "jcobbb", ["proy"] = "broky"
        };
        foreach (var (id, nick) in expected)
        {
            var player = DataPlayers.Get(id);
            FeatureChecks.Check(player != null && player.Nick == id && IdentityAliasRuntime.PlayerNick(player) == nick,
                $"the saved player {id} displays as {nick}");
        }
        var freeAgent = DataPlayers.Get("maj1a");
        FeatureChecks.Check(freeAgent != null && IdentityAliasRuntime.PlayerNick(freeAgent) == "maj1me",
            "the historical free-agent nickname survives generated career attributes");
        Plugin.Logger.LogInfo("IDENTITY DATA RUNTIME CHECKS PASSED");
    }

    internal static void Export()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Use a marked isolated test save.");
        var source = Environment.GetEnvironmentVariable("DUALROSTER_IDENTITY_SOURCE");
        if (string.IsNullOrWhiteSpace(source) || !File.Exists(source))
            throw new FileNotFoundException("Missing database reference.");
        var entries = EmdbExtractor.ExtractEmdbToMemory(source);
        if (entries == null || entries.Count == 0) throw new InvalidDataException("The game did not open the reference database.");

        var destination = Path.Combine(MessagePackStorage.PATH, "identity-export");
        Directory.CreateDirectory(destination);
        foreach (var entry in entries)
        {
            var fileName = Path.GetFileName(entry.Key);
            Plugin.Logger.LogInfo($"IDENTITY DATA {fileName} ({entry.Value.Length} chars)");
            if (!fileName.Contains("team", StringComparison.OrdinalIgnoreCase) &&
                !fileName.Contains("player", StringComparison.OrdinalIgnoreCase)) continue;
            File.WriteAllText(Path.Combine(destination, fileName), entry.Value);
        }
        Plugin.Logger.LogInfo("IDENTITY DATA EXPORT PASSED");
    }
}
#endif
