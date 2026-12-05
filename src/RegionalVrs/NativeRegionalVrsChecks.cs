#if DUALROSTER_TESTING
using System.Diagnostics.CodeAnalysis;
using DualRoster.Identity;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.RegionalVrs;

internal static class NativeRegionalVrsChecks
{
    internal static void Run()
    {
        Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-fresh-career")),
            "a fresh isolated career is required");
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        Check(academy != null, "the career has an academy");
        var rankings = NativeRegionalMajor.CurrentRosterTable();
        Check(rankings.Any(team => team.Id == main.Id) && rankings.Any(team => team.Id == academy.Id),
            "the native world ranking lists the two owned rosters independently");

        var tournament = FirstMajor();
        var engine = TournamentEngine.Instance;
        OpenInvitations(engine, tournament, main, academy);
        var registration = RegionalMajorStore.Active()!.Registrations[tournament.Id];
        var initial = registration.Plan()!.Initial;
        Check(initial.Count == 32 && initial.Any(seat => seat.Team.Id == main.Id) && initial.Any(seat => seat.Team.Id == academy.Id),
            "the opened Major had 32 regional invitations with both owned rosters eligible");
        Check(!Rules.Registered(tournament, main) && !Rules.Registered(tournament, academy), "invitations do not enter owned rosters automatically");
        Check(MajorLetters(tournament).OrderBy(forAcademy => forAcademy).SequenceEqual(new[] { false, true }),
            "the native calendar sent one incoming invitation per owned roster");

        engine.RegisterPlayer(tournament, main);
        engine.RegisterPlayer(tournament, academy);
        Check(tournament.Participants.Count == 32 && Rules.Registered(tournament, main) && Rules.Registered(tournament, academy),
            "accepting both native registrations fills exactly 32 seats");
        engine.UnregisterPlayer(tournament, academy);
        Check(Rules.Registered(tournament, main) && !Rules.Registered(tournament, academy), "withdrawing the academy keeps the main roster");

        GlobalValues.CurrentDate = tournament.DateQualification;
        DataTournaments.RefreshActiveTournamentsCache(true);
        engine.CheckEvents();
        var testRoot = Path.GetFullPath(MessagePackStorage.PATH).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var sidecarPath = Path.GetFullPath(Path.Combine(testRoot, SlotController.CurrentSlot, "DualRoster", $"vrs-{GlobalValues.WorldSeed}.json"));
        Check(sidecarPath.StartsWith(testRoot, StringComparison.OrdinalIgnoreCase) && File.Exists(sidecarPath),
            "regional state is kept with the isolated career slot");
        RegionalMajorStore.ReloadForTest();
        var settled = RegionalMajorStore.Active()!.Registrations[tournament.Id].Field;
        Check(settled is { Length: 32 }, "the native qualification date closes the field at 32 and preserves it across state reload");
        AssertField(initial, settled!, academy.Id);
        AssertSeeds(tournament, settled!);
        Plugin.Logger.LogInfo("REGIONAL VRS NATIVE CHECKS PASSED");
    }

    private static DataTournament FirstMajor()
    {
        var today = GlobalValues.CurrentDate;
        return DataTournaments.GetByDateRange(today, today.AddDays(370), null).ToArray()
            .Where(tournament => tournament.Tier == TournamentType.Major && tournament.State == TournamentState.Upcoming)
            .MinBy(tournament => tournament.DateRegistration.Ticks)
            ?? throw new InvalidOperationException("No unopened native Major is scheduled.");
    }

    private static void OpenInvitations(TournamentEngine engine, DataTournament tournament, DataTeam main, DataTeam academy)
    {
        // Promote the career club for this disposable fixture. Native actors and citizenships stay real.
        NativeRegionalMajor.TestInviteStanding = roster => roster.Id == main.Id ? roster with { Standing = -2 } :
            roster.Id == academy.Id ? roster with { Standing = -1 } : roster;
        try
        {
            GlobalValues.CurrentDate = tournament.DateRegistration;
            DataTournaments.RefreshActiveTournamentsCache(true);
            engine.CheckEvents();
            Check(tournament.State == TournamentState.Registration, "native CheckEvents opened the Major registration");
        }
        finally { NativeRegionalMajor.TestInviteStanding = null; }
    }

    private static IEnumerable<bool> MajorLetters(DataTournament tournament)
    {
        foreach (var email in DataEmails.Emails)
            if (email.IsIncoming && Invitations.Content(email) is { } content && content.TournamentData?.Id == tournament.Id)
                yield return content.ForAcademy;
    }

    private static void AssertField(IReadOnlyList<RegionalMajorSeat> initial, IReadOnlyList<RegionalMajorSeat> field, string withdrawn)
    {
        var former = initial.Single(seat => seat.Team.Id == withdrawn);
        var originalIds = initial.Select(seat => seat.Team.Id).ToHashSet(StringComparer.Ordinal);
        var reserve = field.Single(seat => !originalIds.Contains(seat.Team.Id));
        Check(reserve.Team.Region == former.Team.Region && reserve.Stage == former.Stage,
            "the replacement took the same region and stage");
        foreach (var stage in Enumerable.Range(1, 3))
            foreach (var region in VrsRegions.All)
                Check(field.Count(seat => seat.Stage == stage && seat.Team.Region == region) ==
                    initial.Count(seat => seat.Stage == stage && seat.Team.Region == region), $"locked quota {region} stage {stage}");
    }

    private static void AssertSeeds(DataTournament tournament, IReadOnlyList<RegionalMajorSeat> field)
    {
        if (tournament.Stages[0].Participants.Count == 0) tournament.Seed();
        foreach (var stage in Enumerable.Range(1, 3))
        {
            var expected = field.Where(seat => seat.Stage == stage).Select(seat => seat.Team.Id).ToHashSet(StringComparer.Ordinal);
            var actual = tournament.Stages[stage - 1].Participants.ToArray();
            Check(expected.Count == actual.Length && expected.SetEquals(actual.Select(team => team.TeamId)),
                $"native seeded participants exactly match the regional invite list for Stage {stage}");
        }
    }

    internal static void VerifyRankingButtons(HomeWindow_rd2 home)
    {
        home.SetupRanks();
        var filter = GameObject.Find(RegionalRankingDisplay.FilterName);
        Check(filter != null && filter.transform.IsChildOf(home.transform), "regional filters are displayed inside the game home page");
        var table = NativeRegionalMajor.CurrentRosterTable();
        foreach (var region in VrsRegions.All)
        {
            var button = filter.transform.Find("VrsRegion" + region)?.GetComponent<Button>();
            Check(button != null && button.interactable, $"native rankings can be filtered by {region}");
            button.onClick.Invoke();
            var top = table.Where(row => row.Region == region).Take(5).ToArray();
            Check(top.Length == 5, $"the {region} fixture has at least five ranked teams");
            for (var i = 0; i < top.Length; i++)
            {
                var team = DataTeams.Get(top[i].Id);
                var name = IdentityDisplay.TeamNameText(team, team.Name);
                Check(home.ranks[i].nameTxt.text == name, $"{region} #{i + 1} displays {name} in the correct native ranking order");
            }
        }
    }

    private static void Check([DoesNotReturnIf(false)] bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Regional VRS: " + label);
        Plugin.Logger.LogInfo("PASS: regional VRS " + label);
    }
}
#endif
