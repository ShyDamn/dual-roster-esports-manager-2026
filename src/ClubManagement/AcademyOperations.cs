using DualRoster.Shared;
using HarmonyLib;

namespace DualRoster.ClubManagement;

internal static class AcademyOperations
{
    private const string FacilityReference = "Dual Roster · Academy training centre";
    private const string PrReference = "Dual Roster · Academy media day";
    internal const int LeasePrice = 8_000;
    internal const int LeaseDays = 30;
    private const int PrCooldown = 14;
    private const int PrGain = 2;

    internal static string? AssignStaff(DataTeam from, DataTeam to, StaffRole role)
    {
        var staff = DataStaffs.GetByRoleAndTeam(role, from.Id);
        if (staff == null || staff.Contract?.IsContract != true || staff.TeamId != from.Id)
            return UiText.T("На исходной должности нет сотрудника.", "There is no contracted staff member in that position.");
        if (DataStaffs.GetByRoleAndTeam(role, to.Id) != null)
            return UiText.T("Должность в выбранном составе занята.", "That position is already filled in the destination roster.");
        from.RemoveUser(staff);
        try { to.AddUser(staff); }
        catch
        {
            to.RemoveUser(staff);
            from.AddUser(staff);
            throw;
        }
        return null;
    }

    internal static DateTime? FacilityEnd(BudgetLedger? ledger) => LastPayment(ledger, FacilityReference)?.AddDays(LeaseDays);

    internal static string? RentFacility(DataTeam academy)
    {
        var ledger = DataFinances.LedgerOfUserSquad(academy);
        var date = Today;
        if (FacilityEnd(ledger) > date)
            return UiText.T("База уже оплачена на текущий период.", "The training centre is already paid for this period.");
        return TrySpend(ledger, LeasePrice, FinanceType.SHOP, BudgetType.OPERATIONAL, FacilityReference);
    }

    internal static int PrPrice => FinancesEventEngine.Instance?._socialMediaPrice ?? 0;

    internal static string? RunPrEvent(DataTeam academy)
    {
        var manager = DataStaffs.GetByRoleAndTeam(StaffRole.PrManager, academy.Id);
        if (manager?.PhysicalStatus?.CurrentStatus != PhysicalStatusType.Active)
            return UiText.T("Нужен доступный PR-менеджер академии.", "The academy needs an available PR manager.");
        var ledger = DataFinances.LedgerOfUserSquad(academy);
        if (LastPayment(ledger, PrReference)?.AddDays(PrCooldown) > Today)
            return UiText.T("Медиадень доступен раз в 14 дней.", "Media day can be held every 14 days.");
        if (PlayerAvailability.Busy(academy, 1))
            return UiText.T("На сегодня назначен турнир. Выбери свободный день.", "A tournament is scheduled today. Pick a free day.");
        if (MapRotation.MapRotationService.IsCampScheduled(academy, Today) ||
            SponsorObligations.SponsorObligationsService.HasRosterCommitment(academy, Today))
            return UiText.T("Этот день уже занят буткемпом или работой со спонсором.", "A map bootcamp or sponsor commitment is already scheduled today.");
        var roster = academy.GetMainSquadPlayers();
        var players = Enumerable.Range(0, roster.Count).Select(i => roster[i])
            .Where(x => x != null && x.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active).ToArray();
        if (players.Length < 3)
            return UiText.T("Для медиадня нужны три доступных игрока.", "Media day needs at least three available players.");
        var error = TrySpend(ledger, PrPrice, FinanceType.ATTEND, BudgetType.MARKETING, PrReference);
        if (error != null) return error;
        foreach (var player in players)
        {
            player.PhysicalStatus.SetAttend(1);
            player.AddPrWithinCeiling(PrGain);
        }
        return null;
    }

    internal static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static DateTime? LastPayment(BudgetLedger? ledger, string reference)
    {
        if (ledger?.Transactions == null) return null;
        for (var i = ledger.Transactions.Count - 1; i >= 0; i--)
        {
            var transaction = ledger.Transactions[i];
            if (transaction.Amount < 0 && transaction.Description == reference && transaction.Date.Ticks <= GlobalValues.CurrentDate.Ticks)
                return new DateTime(transaction.Date.Ticks).Date;
        }
        return null;
    }

    private static string? TrySpend(BudgetLedger? ledger, int cost, FinanceType type, BudgetType budget, string reference)
    {
        var engine = FinancesEventEngine.Instance;
        if (ledger == null || engine == null || cost <= 0)
            return UiText.T("Бюджет академии недоступен.", "The academy budget is unavailable.");
        if (ledger.Get(budget) < cost)
            return UiText.T("В бюджете академии не хватает средств.", "The academy budget has insufficient funds.");
        if (engine.GetBudgetTypeByFinance(type) == budget)
            engine.FinanceOperation(-cost, type, reference, ledger);
        else
        {
            // Some native categories have a different default budget. Retain an ordinary
            // native transaction while posting this expense to its actual academy budget.
            var transaction = new DataTransaction(-cost, type, budget, reference, ledger.Transactions);
            ledger.Add(budget, -cost);
            ledger.Transactions.Add(transaction);
        }
        return null;
    }
}

[HarmonyPatch(typeof(SlotController), nameof(SlotController.MoveAcademyStaffToParentClub))]
internal static class AcademyStaffMigrationPatch
{
    [ThreadStatic] private static string? _loadingTeamId;

    internal static void SetLoadingTeam(string teamId) => _loadingTeamId = teamId;

    private static void Prefix(ref Il2CppSystem.Collections.Generic.IEnumerable<DataStaff> __0)
    {
        var mainId = _loadingTeamId ?? GlobalValues.DataTeam?.Id;
        _loadingTeamId = null;
        if (__0 == null || string.IsNullOrEmpty(mainId)) return;
        var staffList = __0.TryCast<Il2CppSystem.Collections.Generic.IReadOnlyList<DataStaff>>();
        var staffCount = staffList?.TryCast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataStaff>>()?.Count;
        if (staffList == null || staffCount == null) return;
        var filtered = new Il2CppSystem.Collections.Generic.List<DataStaff>();
        for (var i = 0; i < staffCount.Value; i++)
        {
            var staff = staffList[i];
            if (staff == null) continue;
            var team = string.IsNullOrEmpty(staff.TeamId) ? null : DataTeams.Get(staff.TeamId);
            if (team?.IsAcademy == true && team.OriginTeamId == mainId && staff.Role is (StaffRole.Coach or StaffRole.PrManager)) continue;
            filtered.Add(staff);
        }
        __0 = filtered.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataStaff>>();
    }
}

// In this game build the save loader passes the incoming club id to this repair
// directly before academy staff migration, before GlobalValues.DataTeam is set.
[HarmonyPatch(typeof(SlotController), nameof(SlotController.HealLeftoverTutorialClubs))]
internal static class LoadedClubIdentityPatch
{
    private static void Postfix(string __1) => AcademyStaffMigrationPatch.SetLoadingTeam(__1);
}

[HarmonyPatch(typeof(MapTrainingEngine), nameof(MapTrainingEngine.NextDay))]
internal static class AcademyMapTrainingPatch
{
    private static string? _lastTick;

    private static void Postfix()
    {
        var team = GlobalValues.DataTeam?.GetAcademyTeam();
        if (team == null || team.IsDisbanded) return;
        var tick = $"{SlotController.CurrentSlot}|{team.Id}|{GlobalValues.CurrentDate.Ticks}";
        if (_lastTick == tick) return;
        _lastTick = tick;
        if (PlayerAvailability.Busy(team, 1) || MapRotation.MapRotationService.CanTrainToday(team)) return;
        var coach = DataStaffs.GetByRoleAndTeam(StaffRole.Coach, team.Id);
        var facility = AcademyOperations.FacilityEnd(DataFinances.Academy) > AcademyOperations.Today;
        var gain = (coach?.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active ? .12f : 0f) + (facility ? .18f : 0f);
        if (gain <= 0 || team.MapTraining == null) return;
        foreach (var map in MapTrainingEngine.GetEffectiveTrainingMaps(team))
        {
            team.MapTraining.TryGetValue(map, out var skill);
            team.MapTraining[map] = Math.Clamp(skill + gain, 0f, 100f);
        }
    }
}
