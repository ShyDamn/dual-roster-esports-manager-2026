#if DUALROSTER_TESTING
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.RegionalVrs;

internal static class NativeMajorEntryChecks
{
    internal static void Run()
    {
        var today = GlobalValues.CurrentDate;
        var team = GlobalValues.DataTeam;
        FeatureChecks.Check(new DateTime(today.Ticks).Date == new DateTime(2028, 11, 18),
            "November 18 Phantom save loaded");
        var major = DataTournaments.GetByDateRange(today, today.AddDays(30), null).ToArray()
            .Single(tournament => tournament.Tier == TournamentType.Major);
        FeatureChecks.Check(major.State == TournamentState.Registration && !Rules.Registered(major, team),
            "the Major is still accepting registrations and Phantom has a free slot");
        FeatureChecks.Check(DataTournaments.TryGetTeamActiveTournament(team.Id, out var rivals) &&
            rivals.Name.Contains("Rivals", StringComparison.Ordinal), "Phantom is still playing BLAST Rivals");
        FeatureChecks.Check(CareerInvitations.EarlyInvites.Eligibility(major, team) == true,
            "Phantom's frozen VRS invitation is accepted");
        var seat = NativeRegionalMajor.EntrySeat(major, team);
        var first = MajorAttendance.FirstMatchDay(major, team);
        var arrival = MajorAttendance.ArrivalDay(major, team);
        FeatureChecks.Check(seat?.Stage == 3 && first > new DateTime(major.DateStart.Ticks).Date &&
            arrival.AddDays(1) == first, "the cutoff seat is Stage 3 with its own arrival and first match");
        var reason = Rules.CannotEnter(major, team);
        Plugin.Logger.LogInfo($"MAJOR ENTRY: major={major.Id}, date={new DateTime(today.Ticks):yyyy-MM-dd}, " +
            $"close={new DateTime(major.DateQualification.Ticks):yyyy-MM-dd}, stage={seat?.Stage}, " +
            $"arrival={arrival:yyyy-MM-dd}, first={first:yyyy-MM-dd}, " +
            $"end of Rivals={new DateTime(rivals.DateEnd.Ticks):yyyy-MM-dd}, reason={reason}");
        FeatureChecks.Check(reason == null, "the preceding tournament does not block the Major application");
        var rivalsEnd = rivals.DateEnd;
        try
        {
            rivals.DateEnd = rivalsEnd.AddDays((first - new DateTime(rivalsEnd.Ticks).Date).Days);
            FeatureChecks.Check(MajorAttendance.ConflictingTournament(major, team)?.Id == rivals.Id &&
                TournamentEngine.Instance.TryRegisterPlayer(major, team) == TournamentRegistration.Refused,
                "a real overlap with Stage 3 still blocks native registration");
        }
        finally { rivals.DateEnd = rivalsEnd; }
        MainWindows.Instance.SwitchWindows("tournament", major, false);
        var window = MainWindows.Instance._currentWindow?.TryCast<TournamentWindow>();
        FeatureChecks.Check(window?._tournament?.Id == major.Id, "the Major opens in its native overview");
        window!.ShowOverview();
        var overview = UnityEngine.Object.FindObjectOfType<TournamentOverview>();
        var entry = overview?.GetComponentsInChildren<Button>(false)
            .FirstOrDefault(button => button.transform.parent?.parent?.name == "MainEntry");
        FeatureChecks.Check(entry != null && entry.interactable && entry.gameObject.activeInHierarchy,
            "Enter main roster is available on the Major overview");
        entry!.onClick.Invoke();
        FeatureChecks.Check(Rules.Registered(major, team) && Rules.Registered(rivals, team) &&
            GlobalValues.CurrentDate.Ticks == today.Ticks, "the native overview registers Phantom on the same day");
        major.State = TournamentState.Qualification;
        NativeRegionalMajor.CloseRegistration(major);
        FeatureChecks.Check(NativeRegionalMajor.SeedStages(major)?.GetValueOrDefault(team.Id) == 3 &&
            major.Participants.Count == 32, "the registration closes with 32 teams and Phantom in Stage 3");
        major.Seed();
        FeatureChecks.Check(major.Stages[2].HasParticipant(team.Id) && !major.Stages[0].HasParticipant(team.Id),
            "the native Stage 3 bracket contains Phantom");
        Plugin.Logger.LogInfo("MAJOR ENTRY CHECKS PASSED");
    }
}
#endif
