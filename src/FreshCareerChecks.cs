#if DUALROSTER_TESTING
namespace DualRoster;

internal static class FreshCareerChecks
{
    internal static void Create(MainMenuInitializer menu, string teamId)
    {
        var saveRoot = MessagePackStorage.PATH;
        if (!Plugin.TestMode || !File.Exists(Path.Combine(saveRoot, ".dualroster-test-copy")) ||
            !File.Exists(Path.Combine(saveRoot, ".dualroster-fresh-career")) || Directory.EnumerateDirectories(saveRoot).Any())
            throw new InvalidOperationException("Use a new marked career directory.");

        var team = DataTeams.Get(teamId) ?? throw new InvalidOperationException($"Test club {teamId} is unavailable.");
        menu.StartNewGame();
        SlotController.GeneratePendingSlot();
        menu._managerModel = new Manager
        {
            Id = Guid.NewGuid().ToString("N"),
            Nick = "Тест",
            Name = "Тест",
            Surname = "Тест",
            IsMale = true,
            BirthDay = new Il2CppSystem.DateTime(1990, 1, 1),
            Nation = team.Country,
            Attributes = new Attributes()
        };
        menu._organizationModel = team;
        var unattended = Environment.GetEnvironmentVariable("DUALROSTER_ADVANCED_CAREER_CHECKS") == "continuous";
        menu.ConfirmContract(false, false, unattended, 2026);
        Plugin.Logger.LogInfo($"FRESH CAREER CREATED: team={teamId}, slot={SlotController.CurrentSlot}");
    }
}
#endif
