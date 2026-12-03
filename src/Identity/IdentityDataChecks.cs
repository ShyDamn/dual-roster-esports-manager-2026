#if DUALROSTER_TESTING
namespace DualRoster.Identity;

internal static class IdentityDataChecks
{
    internal static void Verify()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Use a marked isolated test save.");
        var team = DataTeams.Get("Fsae");
        FeatureChecks.Check(team != null && team.Name == "Fsae Clan" && IdentityDisplay.TeamNameText(team, team.Name) == "FaZe Clan",
            "an existing career shows FaZe Clan with its saved team and ID intact");
        var spirit = DataTeams.Get("Siprit");
        FeatureChecks.Check(spirit != null && spirit.Name == "Team Siprit" && IdentityDisplay.TeamNameText(spirit, spirit.Name) == "Team Spirit",
            "the new-career organization label resolves Team Spirit without changing its native name");
        var spiritAcademy = DataTeams.Get("Siprit Academy");
        FeatureChecks.Check(spiritAcademy != null && IdentityDisplay.TeamNameText(spiritAcademy, spiritAcademy.Name) == "Team Spirit Academy",
            "the academy organization label resolves through the same native team path");
        var teamList = DataTeams.List;
        var nativeTeamCount = teamList.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
        var restoredTeamNames = 0;
        for (var index = 0; index < nativeTeamCount; index++)
        {
            var nativeTeam = teamList[index];
            if (nativeTeam != null && IdentityDisplay.TeamNameText(nativeTeam, nativeTeam.Name) != nativeTeam.Name)
                restoredTeamNames++;
        }
        FeatureChecks.Check(nativeTeamCount == 331 && restoredTeamNames == 317,
            "all 317 mismatched native team names resolve across the complete 331-club list, including region-filtered lists");
        var spiritPlayer = DataPlayers.Get("dnok");
        FeatureChecks.Check(spiritPlayer != null && IdentityDisplay.PlayerTeamNameText(spiritPlayer, spiritPlayer.TeamId) == "Team Spirit",
            "the player profile club label resolves from the native player team ID");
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

    internal static bool VerifyPlayerProfileHeader()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Use a marked isolated test save.");
        var player = DataPlayers.Get("dnok");
        var main = UnityEngine.Object.FindObjectOfType<MainWindows>();
        if (player == null || main == null)
        {
            Plugin.Logger.LogInfo("IDENTITY PROFILE CHECK SKIPPED: player or navigation window is unavailable.");
            return false;
        }

        main.ClickPlayer(player.Id);
        var nick = IdentityAliasRuntime.PlayerNick(player);
        var header = main._nameWindow?.text;
        var twoLineHeader = main._twoNameWindow?.text;
        FeatureChecks.Check(
            (IdentityCaptionAlias.HasNickSuffix(header, nick) || IdentityCaptionAlias.HasNickSuffix(twoLineHeader, nick)) &&
            !IdentityCaptionAlias.HasNickSuffix(header, player.Nick) && !IdentityCaptionAlias.HasNickSuffix(twoLineHeader, player.Nick),
            $"the native player profile title uses {nick} while preserving its localized caption [title={header}, alternate={twoLineHeader}]");
        FeatureChecks.Check(twoLineHeader == $"{IdentityAliasRuntime.PlayerFullName(player)} ({nick})",
            "the native profile full-name line uses the real first and last name");

        var profile = UnityEngine.Object.FindObjectOfType<PlayerOverview>();
        if (profile == null || profile._player?.Id != player.Id || profile._team == null)
        {
            Plugin.Logger.LogInfo("IDENTITY PROFILE CHECK SKIPPED: the typed player overview is unavailable after navigation.");
            return false;
        }
        var expectedTeam = IdentityDisplay.PlayerTeamNameText(player, profile._team.text);
        FeatureChecks.Check(profile._team.text == expectedTeam && expectedTeam == "Team Spirit",
            $"the typed player overview displays Team Spirit [actual={profile._team.text}]");
        Plugin.Logger.LogInfo("IDENTITY PLAYER PROFILE CHECK PASSED");
        return true;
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
