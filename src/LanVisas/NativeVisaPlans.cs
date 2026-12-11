using DualRoster.CareerInvitations;
using DualRoster.RegionalVrs;
using DualRoster.RosterRules;
using DualRoster.Shared;
using DualRoster.TournamentFormats;

namespace DualRoster.LanVisas;

internal sealed record NativeVisaPlan(string Key, DateTime Deadline, DateTime Arrival, VisaCase[] Cases, string? NamedReserve, VisaDecision Decision);

internal static class NativeVisaPlans
{
    private const int NoticeDays = 15;

    internal static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    internal static DateTime Arrival(DataTournament tournament, DataTeam team) => tournament.Tier == TournamentType.Major
        ? MajorAttendance.ArrivalDay(tournament, team)
        : (EplPlayoffTravel.FirstMatchDay(tournament) ?? new DateTime(tournament.DateStart.Ticks).Date).AddDays(-1);

    internal static DateTime FilingDay(DataTournament tournament)
    {
        var registration = new DateTime(tournament.DateRegistration.Ticks).Date;
        if (registration.Year <= 1) return registration;
        // Native T1 registration can open four days before the first match. Travel preparations
        // for invited rosters start in the earlier invitation window.
        return tournament.Tier switch
        {
            TournamentType.Major => InvitationSchedule.ForMajor(new DateTime(tournament.DateStart.Ticks), registration).Opens,
            TournamentType.T1 => InvitationSchedule.ForDirectEvent(registration).Opens,
            _ => registration
        };
    }

    internal static NativeVisaPlan? Inspect(DataTournament tournament, DataTeam team, RosterRuleRecord? entry)
    {
        if (!tournament.IsLan || !VisaPolicy.IsSupportedHost(tournament.Country) ||
            tournament.State == TournamentState.Finished || !Rules.Registered(tournament, team) ||
            entry is not { Locked: true, Automatic: true } || entry.RegisteredCorePlayerIds.Length != RosterRulePolicy.CoreSize)
            return null;
        var arrival = Arrival(tournament, team);
        var deadline = VisaPolicy.Deadline(arrival);
        var filed = FilingDay(tournament);
        if (filed.Year <= 1 || (deadline - filed).Days < VisaPolicy.MinimumNoticeDays) return null;
        var key = VisaPolicy.CaseKey(tournament.Id, team.Id, deadline, entry.RegisteredCorePlayerIds);
        var visaSeed = VisaPolicy.CaseKey(tournament.Id, team.Id, new DateTime(tournament.DateStart.Ticks));
        var cases = entry.RegisteredCorePlayerIds.Select(CaseFor).OfType<VisaCase>().Where(item => item.AtRisk).ToArray();
        if (cases.Length == 0) return null;
        var reserve = entry.EmergencySubstitutePlayerId;
        var canReserve = cases.Length == 1 && reserve != null && CaseFor(reserve)?.AtRisk != true &&
            (entry.Mode != TournamentRosterMode.MajorInvitedCore ||
             TournamentRosterRuleService.MajorSubstitutePreservesRegion(entry.RegisteredCorePlayerIds, cases[0].PlayerId, reserve)) &&
            team.FullSquad?.Contains(reserve) == true &&
            DataPlayers.Get(reserve) is { Retired: false } player && player.TeamId == team.Id;
        return new NativeVisaPlan(key, deadline, arrival, cases, reserve, new VisaDecision(cases, reserve, canReserve));

        VisaCase? CaseFor(string id) => VisaPolicy.Evaluate(visaSeed, id, DataPlayers.Get(id)?.Country, tournament.Country, filed, deadline);
    }

    internal static bool CanClearAiMajorRoster(DataTournament tournament, RegionalRoster roster)
    {
        if (!tournament.IsLan || !VisaPolicy.IsSupportedHost(tournament.Country) ||
            DataTeams.Get(roster.Id) is not { } team || Rules.IsPlayerTeam(team)) return true;
        var filed = FilingDay(tournament);
        if (filed.Year <= 1 || Today <= filed) return true;
        var first = new DateTime(tournament.DateStart.Ticks).Date;
        var seed = VisaPolicy.CaseKey(tournament.Id, team.Id, new DateTime(tournament.DateStart.Ticks));
        var refused = roster.Players.Where(id => VisaPolicy.IsConfirmedRefusal(CaseFor(id, first), filed, Today)).ToArray();
        if (refused.Length == 0) return true;
        var deadline = VisaPolicy.Deadline(Arrival(tournament, team));
        var reserve = refused.Length == 1 && TournamentRosterRuleService.SubstituteIds(team).Any(id =>
            CaseFor(id, deadline)?.AtRisk != true &&
            TournamentRosterRuleService.MajorSubstitutePreservesRegion(roster.Players, refused[0], id));
        return VisaPolicy.CanClearRoster(refused.Length, reserve);

        VisaCase? CaseFor(string id, DateTime cutoff) => VisaPolicy.Evaluate(seed, id, DataPlayers.Get(id)?.Country, tournament.Country, filed, cutoff);
    }

    internal static void NotifyUpcoming()
    {
        if (GlobalValues.DataTeam is not { } main || RosterRuleStore.ForCurrentCareer() is not { } rosterStore ||
            !rosterStore.TryGetAll(out var entries, out _) || entries.Count == 0 || VisaBook.Open() is not { } book) return;
        var today = Today;
        var academy = main.GetAcademyTeam();
        foreach (var entry in entries)
        {
            var team = entry.TeamId == main.Id ? main : entry.TeamId == academy?.Id ? academy : null;
            if (team is not { IsDisbanded: false } || DataTournaments.Get(entry.TournamentId) is not { } tournament ||
                !tournament.IsLan || tournament.DateEnd.Ticks < today.Ticks ||
                tournament.DateStart.Ticks > today.AddDays(NoticeDays + 4).Ticks) continue;
            Notify(tournament, team, entry, book, today);
        }
    }

    internal static void NotifyRegistration(DataTournament tournament, DataTeam team)
    {
        if (!tournament.IsLan || !VisaPolicy.IsSupportedHost(tournament.Country) ||
            !Rules.IsPlayerTeam(team) || !Rules.Registered(tournament, team) || VisaBook.Open() is not { } book) return;
        Notify(tournament, team, TournamentRosterRuleService.GetSubmission(tournament, team), book, Today);
    }

    private static void Notify(DataTournament tournament, DataTeam team, RosterRuleRecord? entry, VisaBook book, DateTime today)
    {
        if (Inspect(tournament, team, entry) is not { } plan ||
            today < plan.Deadline.AddDays(-NoticeDays) || today > plan.Deadline || book.Find(plan.Key, today) != null) return;
        SendNotice(tournament, team, plan);
        book.Save(new VisaPlanRecord(plan.Key, today));
    }

    internal static (NativeVisaPlan Plan, VisaPlanRecord Record)? Current(DataTournament tournament, DataTeam team)
    {
        if (Inspect(tournament, team, TournamentRosterRuleService.GetSubmission(tournament, team)) is not { } plan ||
            VisaBook.Open()?.Find(plan.Key, Today) is not { } record) return null;
        return (plan, record);
    }

    internal static bool ConfirmReserve(DataTournament tournament, DataTeam team, string expectedKey)
    {
        if (!Rules.IsPlayerTeam(team) || GlobalValues.WatchingMatch || VisaBook.Open() is not { } book ||
            Inspect(tournament, team, TournamentRosterRuleService.GetSubmission(tournament, team)) is not { } plan ||
            plan.Key != expectedKey || Today > plan.Deadline || plan.NamedReserve == null || !plan.Decision.CanAuthorizeReserve ||
            book.Find(plan.Key, Today) is not { } record || record.ReserveOn(Today) != null) return false;
        book.Save(record with { ApprovedReserve = plan.NamedReserve, ApprovedOn = Today });
        return true;
    }

    internal static (VisaDecision Decision, string? Reserve)? ForMatch(DataTeam team, RosterRuleRecord record)
    {
        if (DataTournaments.Get(record.TournamentId) is not { IsLan: true } tournament ||
            Inspect(tournament, team, record) is not { } plan || Today < plan.Arrival ||
            VisaBook.Open()?.Find(plan.Key, Today) is not { } caseRecord) return null;
        return (plan.Decision, plan.Decision.ActiveReserve(caseRecord.ReserveOn(Today)));
    }

    internal static string Detail(DataTeam team, NativeVisaPlan plan, VisaPlanRecord? record)
    {
        var date = DateText(plan.Deadline);
        var blocked = string.Join(", ", plan.Cases.Select(item => $"{TournamentRosterRuleService.PlayerName(item.PlayerId)} (" +
            (item.ExpectedClearance is { } expected
                ? UiText.T($"ожидается {DateText(expected)}", $"expected {DateText(expected)}")
                : UiText.T("отказ", "refused")) + ")"));
        var message = UiText.T($"{team.Name} · Визовые документы нужны до {date}. Возникли проблемы: {blocked}.",
            $"{team.Name} · Travel documents are due by {date}. Clearance problems: {blocked}.");
        if (plan.NamedReserve != null && plan.Decision.CanAuthorizeReserve)
        {
            var reserve = TournamentRosterRuleService.PlayerName(plan.NamedReserve);
            if (record?.ReserveOn(Today) == plan.NamedReserve)
                return message + UiText.T($" На этом турнире играет {reserve}.", $" {reserve} will play at this event.");
            if (Today <= plan.Deadline)
                return message + UiText.T($" Подтверди запасного {reserve} в обзоре турнира.", $" Confirm substitute {reserve} in the tournament overview.");
        }
        return message + UiText.T(" Без допущенной пятёрки возможен технический проигрыш.", " The team may forfeit if it cannot field five cleared players.");
    }

    private static void SendNotice(DataTournament tournament, DataTeam team, NativeVisaPlan plan)
        => Send(tournament, UiText.T("Состав рискует не получить визы на LAN", "LAN travel clearance at risk"),
            Detail(team, plan, null));

    internal static void ReportMajorReplacements(DataTournament tournament, IReadOnlyList<RegionalMajorSeat> standard,
        IReadOnlyList<RegionalMajorSeat> chosen, IReadOnlySet<string> visaCleared)
    {
        if (GlobalValues.DataTeam is not { } main ||
            !chosen.Any(seat => seat.Team.Id == main.Id || seat.Team.Id == main.GetAcademyTeam()?.Id)) return;
        var lines = standard.Zip(chosen).Where(pair =>
            pair.First.Team.Id != pair.Second.Team.Id && !visaCleared.Contains(pair.First.Team.Id))
            .Select(pair =>
            {
                var blocked = DataTeams.Get(pair.First.Team.Id)?.Name ?? pair.First.Team.Id;
                var reserve = DataTeams.Get(pair.Second.Team.Id)?.Name ?? pair.Second.Team.Id;
                var stage = pair.Second.Stage;
                return UiText.T($"{blocked} не собрала допущенную пятёрку. Место на этапе {stage} получает {reserve}.",
                    $"{blocked} could not field five cleared players. {reserve} takes the Stage {stage} place.");
            }).ToArray();
        if (lines.Length == 0) return;
        Send(tournament, UiText.T("Замены участников Мажора из-за виз", "Major field changes due to visas"),
            string.Join("\n", lines));
    }

    private static string DateText(DateTime date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static void Send(DataTournament tournament, string title, string body)
    {
        var author = new EmailAuthor { Type = EmailAuthorType.Tournament, AuthorId = tournament.Id, Name = tournament.Name };
        var letter = new DataEmail(author, true);
        letter.Initialize();
        letter.Date = GlobalValues.CurrentDate;
        letter.Subject = title;
        letter.BodyBeforeContent = body;
        letter.IsActive = false;
        DataEmails.Add(letter);
    }
}
