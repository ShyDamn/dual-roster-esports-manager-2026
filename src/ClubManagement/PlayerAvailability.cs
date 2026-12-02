using DualRoster.Shared;

namespace DualRoster.ClubManagement;

internal static class PlayerAvailability
{
    internal const int RestDays = 3;

    internal static bool Busy(DataTeam team, int days)
    {
        var date = GlobalValues.CurrentDate;
        for (var i = 0; i < days; i++)
            if (DataTournaments.GetTeamTournamentClashOnDate(team.Id, date.AddDays(i)) != DataTournaments.TournamentDateClash.None)
                return true;
        return false;
    }

    internal static string? ScheduleRest(DataTeam team, DataPlayer player)
    {
        var reason = RestBlock(team, player);
        if (reason != null) return reason;
        player.PhysicalStatus.SetVacation(RestDays);
        return null;
    }

    internal static string? RestBlock(DataTeam team, DataPlayer player)
    {
        if (!Rules.IsPlayerTeam(team) || player.TeamId != team.Id || player.PhysicalStatus?.CurrentStatus != PhysicalStatusType.Active)
            return UiText.T("Игрок недоступен для отпуска.", "The player is unavailable for scheduled leave.");
        var active = 0;
        foreach (var member in team.GetMainSquadThenBench())
            if (member.Id != player.Id && member.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active) active++;
        if (active < 5)
            return UiText.T("В составе должно остаться пять доступных игроков.", "Five available players must remain in the roster.");
        if (Busy(team, RestDays))
            return UiText.T("Отпуск пересекается с турнирным календарём.", "Leave overlaps the tournament calendar.");
        var history = player.PhysicalStatus.History;
        if (history != null)
            for (var i = history.Count - 1; i >= 0; i--)
                if (history[i].Reason == PhysicalStatusChangeReason.VacationStart)
                {
                    if (history[i].Date.AddDays(14).Ticks > GlobalValues.CurrentDate.Ticks)
                        return UiText.T("Следующий отпуск доступен через 14 дней после начала предыдущего.", "Leave can start again 14 days after the previous start.");
                    break;
                }
        return null;
    }

    internal static string Physical(DataPlayer player)
    {
        var status = player.PhysicalStatus;
        if (status == null) return UiText.T("Нет данных", "No data");
        var title = status.CurrentStatus switch
        {
            PhysicalStatusType.Injured => UiText.T("Травма", "Injured"),
            PhysicalStatusType.Sick => UiText.T("Болезнь", "Ill"),
            PhysicalStatusType.Vacation => UiText.T("Отпуск", "On leave"),
            PhysicalStatusType.OnEvent => UiText.T("Медиадень", "Media event"),
            _ => UiText.T("Доступен", "Available")
        };
        if (status.CurrentStatus == PhysicalStatusType.Active || status.Current == null) return title;
        var availability = status.ReturnDurationAndDaysAfterLastStatusChange();
        if (availability == null || availability.Count < 2) return title;
        return title + UiText.T($" · ещё {Math.Max(0, availability[0] - availability[1])} дн.", $" · {Math.Max(0, availability[0] - availability[1])} days left");
    }

    internal static string Morale(DataPlayer player)
    {
        var status = player.MentalStatus;
        if (status == null) return UiText.T("Нет данных", "No data");
        var mood = status.CurrentStatus switch
        {
            MentalStatusType.Crushed => UiText.T("Подавлен", "Crushed"),
            MentalStatusType.Burnout => UiText.T("Выгорание", "Burnout"),
            MentalStatusType.Irritated => UiText.T("Раздражён", "Irritated"),
            MentalStatusType.Depressed => UiText.T("Уныние", "Low mood"),
            MentalStatusType.Nervous => UiText.T("Нервничает", "Nervous"),
            MentalStatusType.Focused => UiText.T("Сосредоточен", "Focused"),
            MentalStatusType.Calm => UiText.T("Спокоен", "Calm"),
            MentalStatusType.Happy => UiText.T("Доволен", "Happy"),
            MentalStatusType.Motivated => UiText.T("Мотивирован", "Motivated"),
            _ => UiText.T("На подъёме", "Energized")
        };
        var history = status.History;
        var count = history?.TryCast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<MentalChanges>>()?.Count ?? 0;
        if (count == 0) return mood;
        var last = history![count - 1];
        var reason = last.Reason switch
        {
            MentalChangeReason.MatchWin => UiText.T("победа", "match win"),
            MentalChangeReason.MatchLoss => UiText.T("поражение", "match loss"),
            MentalChangeReason.PsychologistSession => UiText.T("психолог", "psychologist"),
            MentalChangeReason.FinancialBonus => UiText.T("премия", "bonus"),
            MentalChangeReason.MoraleRecovery => UiText.T("восстановление", "recovery"),
            MentalChangeReason.LockerRoomToxicity => UiText.T("напряжение в команде", "team tension"),
            MentalChangeReason.PromiseFulfilled => UiText.T("обещание выполнено", "promise kept"),
            MentalChangeReason.PromiseFailed => UiText.T("обещание нарушено", "promise broken"),
            MentalChangeReason.MoraleSettling => UiText.T("адаптация", "settling in"),
            _ => UiText.T("разговор", "conversation")
        };
        return mood + $" · {reason}";
    }
}
