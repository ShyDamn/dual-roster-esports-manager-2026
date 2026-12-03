using System.Security.Cryptography;
using System.Text;
using DualRoster.Bounty;
using DualRoster.MapRotation;
using DualRoster.Shared;

namespace DualRoster.SponsorObligations;

internal static class SponsorObligationsService
{
    private const string FallbackSponsor = "Northstar Gear";

    internal static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    internal static SponsorCampaignRecord? ActiveCampaign(DataTeam team, out string? error)
    {
        error = null;
        if (!SponsorObligationsStore.TryRead(out var document, out error)) return null;
        return FindActive(document, team.Id);
    }

    internal static SponsorCampaignTerms OfferPreview(DataTeam team)
    {
        var (name, nativeSponsor) = ContractedSponsor(team);
        return SponsorObligationsPolicy.NewOffer(Today, team.Id, name ?? FallbackSponsor, nativeSponsor);
    }

    internal static string? Accept(DataTeam team)
    {
        if (!Rules.IsPlayerTeam(team) || string.IsNullOrWhiteSpace(team.Id))
            return UiText.T("Выбери состав своего клуба.", "Choose one of your club's rosters.");
        if (!SponsorObligationsStore.TryRead(out var document, out var error))
            return UiText.T("Данные спонсорской кампании недоступны: ", "Sponsor campaign data is unavailable: ") + error;
        if (FindActive(document, team.Id) != null)
            return UiText.T("У этого состава уже есть активная кампания.", "This roster already has an active campaign.");

        var today = Today;
        document.Campaigns.RemoveAll(campaign => campaign.Closed && today >= campaign.Terms.EndsOn.AddDays(97).Date);
        if (document.Campaigns.Count >= 32)
            return UiText.T("Архив договоров заполнен. Сначала закрой старые кампании.", "The campaign archive is full. Close older campaigns first.");

        var terms = OfferPreview(team);
        var record = new SponsorCampaignRecord
        {
            Terms = terms,
            Progress = terms.Obligations.Select(item => SponsorObligationProgress.Pending(item.Id)).ToArray()
        };
        document.Campaigns.Add(record);
        return SponsorObligationsStore.TryWrite(document, out error)
            ? null
            : UiText.T("Не удалось сохранить договор: ", "Could not save the contract: ") + error;
    }

    internal static DateTime? NextFreeDay(DataTeam team, SponsorDeliverableTerms obligation, SponsorObligationProgress progress)
    {
        var record = ActiveCampaign(team, out _);
        if (record == null) return null;
        var start = Today;
        var days = Math.Max(0, (obligation.GraceEndsOn.Date - start.Date).Days);
        for (var offset = 0; offset <= days; offset++)
        {
            var day = start.AddDays(offset);
            if (!SponsorObligationsPolicy.CanSchedule(record.Terms, obligation, progress, day,
                    HasTournamentConflict(team, day) || BountyRuntime.HasScheduledMatch(team, day),
                    HasOtherCommitment(team.Id, obligation.Id, day)) ||
                MapRotationService.IsCampScheduled(team, day)) continue;
            return day;
        }
        return null;
    }

    internal static string? Schedule(DataTeam team, string obligationId, DateTime date)
    {
        var document = ReadForMutation(out var error);
        if (document == null) return Error("Данные договора недоступны: ", "Contract data is unavailable: ", error);
        var record = FindActive(document, team.Id);
        if (record == null) return UiText.T("Сначала подпиши кампанию.", "Accept the campaign first.");
        var obligation = record.Terms.Obligations.FirstOrDefault(item => item.Id == obligationId);
        if (obligation == null || obligation.Kind == SponsorDeliverableKind.JerseyExposure)
            return UiText.T("Эту активацию нельзя назначить вручную.", "This activation is tracked automatically.");
        var progress = FindProgress(record, obligationId);
        if (progress == null) return UiText.T("Состояние активации не найдено.", "Activation state was not found.");
        var day = date.Date;
        if (HasTournamentConflict(team, day))
            return UiText.T("В этот день стоит турнир. Выбери другую дату.", "A tournament is scheduled that day. Choose another date.");
        if (BountyRuntime.HasScheduledMatch(team, day))
            return UiText.T("В этот день назначен матч Кубка клуба.", "A club cup match is scheduled that day.");
        if (MapRotationService.IsCampScheduled(team, day))
            return UiText.T("Этот день занят картографическим буткемпом.", "That date is occupied by a map bootcamp.");
        if (HasOtherCommitment(team.Id, obligationId, day))
            return UiText.T("В этот день уже есть обязательство состава.", "The roster already has a commitment that day.");
        if (!SponsorObligationsPolicy.CanSchedule(record.Terms, obligation, progress, day, false, false))
            return UiText.T("Выбери дату от подписания до конца льготного срока.", "Choose a date from signing through the grace period.");

        ReplaceProgress(record, progress with { Status = SponsorDeliverableStatus.Scheduled, ScheduledOn = day });
        return Save(document, "Не удалось сохранить дату.", "Could not save the date.");
    }

    internal static string? PerformActivity(DataTeam team, string obligationId, IEnumerable<DataPlayer> selectedPlayers)
    {
        var document = ReadForMutation(out var error);
        if (document == null) return Error("Данные договора недоступны: ", "Contract data is unavailable: ", error);
        var record = FindActive(document, team.Id);
        if (record == null) return UiText.T("У состава нет активной кампании.", "This roster has no active campaign.");
        var obligation = record.Terms.Obligations.FirstOrDefault(item => item.Id == obligationId);
        var progress = FindProgress(record, obligationId);
        if (obligation == null || progress == null || obligation.Kind == SponsorDeliverableKind.JerseyExposure)
            return UiText.T("Эту активацию нельзя провести вручную.", "This activation cannot be completed manually.");
        var ledger = DataFinances.LedgerOfUserSquad(team);
        if (ledger?.Transactions == null)
            return UiText.T("Кошелёк состава недоступен.", "The roster wallet is unavailable.");
        var marker = ReceiptMarker(team.Id, record.Terms.Id, obligation.Id, "credit");
        var priorReceipt = FindTransaction(ledger, marker);
        if (priorReceipt != null)
        {
            Complete(record, obligation.Id, Today, progress.ParticipantIds, progress.SettledPenalty, Math.Max(0, priorReceipt.Amount));
            if (!SaveDocument(document, out error))
                return Error("Выплата уже записана; восстановление статуса не удалось: ", "The payment is already posted, but status recovery failed: ", error);
            return null;
        }
        if (progress.Status != SponsorDeliverableStatus.Scheduled || progress.ScheduledOn == null || progress.ScheduledOn.Value.Date != Today)
            return UiText.T("Активность проводится только в назначенный день. Если дата прошла, переназначь её.",
                "The activity must run on its booked date. Reschedule it if that date has passed.");
        if (Today > obligation.GraceEndsOn.Date)
            return UiText.T("Срок выполнения этой активации закончился.", "The delivery window for this activation has ended.");
        if (HasTournamentConflict(team, Today))
            return UiText.T("Турнирный день нельзя занять спонсорской активностью.", "A sponsor activity cannot occupy a tournament day.");
        if (BountyRuntime.HasScheduledMatch(team, Today))
            return UiText.T("Сегодня назначен матч Кубка клуба.", "A club cup match is scheduled today.");
        if (MapRotationService.IsCampScheduled(team, Today))
            return UiText.T("Буткемп уже занимает расписание состава.", "A map bootcamp already occupies this roster's schedule.");
        if (HasOtherCommitment(team.Id, obligationId, Today))
            return UiText.T("Сегодня уже назначена другая активность состава.", "Another roster activity is already booked today.");

        var attendees = (selectedPlayers ?? Array.Empty<DataPlayer>())
            .Where(player => player != null && player.TeamId == team.Id && player.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active)
            .GroupBy(player => player.Id, StringComparer.Ordinal)
            .Select(group => group.First())
            .Take(5)
            .ToArray();
        if (attendees.Any(player => string.IsNullOrWhiteSpace(player.Id)))
            return UiText.T("У каждого участника должен быть игровой ID.", "Each participant needs a game id.");

        var evidence = new SponsorRosterEvidence(attendees.Select(player => player.Id).ToArray(), Array.Empty<SponsorExposureDay>(), false);
        var assessment = SponsorObligationsPolicy.AssessCompletion(record.Terms, obligation, progress, Today, evidence, record.PenaltiesSettled);
        if (!assessment.Accepted)
            return UiText.T("Условия не выполнены: ", "The terms are not met: ") + TranslatePolicyReason(assessment.Reason);

        ReplaceProgress(record, progress with { ParticipantIds = evidence.ParticipantIds, SettledPenalty = assessment.Penalty });
        if (!SaveDocument(document, out error))
            return Error("Не удалось зафиксировать участников до выплаты: ", "Could not record participants before payment: ", error);
        if (!TryPost(ledger, marker, checked((int)assessment.Credit)))
            return UiText.T("Выплата не проведена; участники не заняли игровой день.", "Payment failed; attendees did not use the roster day.");
        foreach (var player in attendees) player.PhysicalStatus.SetAttend(1);

        Complete(record, obligation.Id, Today, evidence.ParticipantIds, assessment.Penalty, assessment.Credit);
        if (!SaveDocument(document, out error))
            return Error("Выплата записана в кошелёк, но сохранение кампании не удалось. Повтори действие, чтобы восстановить статус: ",
                "The wallet was credited, but campaign state could not be saved. Repeat the action to recover its status: ", error);
        return null;
    }

    internal static bool HasRosterCommitment(DataTeam team, DateTime date)
    {
        if (!SponsorObligationsStore.TryRead(out var document, out _)) return false;
        var day = date.Date;
        return document.Campaigns.Any(campaign => !campaign.Closed && campaign.Terms.TeamId == team.Id &&
            campaign.Progress.Any(state => state.Status == SponsorDeliverableStatus.Scheduled && state.ScheduledOn?.Date == day &&
                campaign.Terms.Obligations.Any(item => item.Id == state.ObligationId && item.Kind != SponsorDeliverableKind.JerseyExposure)));
    }

    internal static SponsorForecast Forecast(DataTeam team, DateTime start, int days = 90)
    {
        if (!SponsorObligationsStore.TryRead(out var document, out _)) return EmptyForecast();
        var record = FindActive(document, team.Id);
        return record == null ? EmptyForecast() : SponsorObligationsPolicy.BuildForecast(record.Terms, record.Progress, start, days);
    }

    internal static void AdvanceDay(DataTeam team, DateTime date)
    {
        var document = ReadForMutation(out _);
        if (document == null) return;
        var record = FindActive(document, team.Id);
        if (record == null) return;
        if (date.Date <= record.Terms.EndsOn.AddDays(7).Date)
            RecordJerseyExposure(team, document, record, date.Date);
        if (date.Date > record.Terms.EndsOn.AddDays(7).Date)
            SettleMissed(team, document, record);
    }

    internal static int ReceiptCount(DataTeam team, string campaignId, string obligationId, string receiptKind)
    {
        var ledger = DataFinances.LedgerOfUserSquad(team);
        if (ledger?.Transactions == null) return 0;
        var marker = ReceiptMarker(team.Id, campaignId, obligationId, receiptKind);
        var count = 0;
        for (var index = 0; index < ledger.Transactions.Count; index++)
            if (ledger.Transactions[index].Description == marker) count++;
        return count;
    }

    private static SponsorObligationsDocument? ReadForMutation(out string? error)
    {
        if (!SponsorObligationsStore.TryRead(out var document, out error)) return null;
        return document;
    }

    private static void RecordJerseyExposure(DataTeam team, SponsorObligationsDocument document, SponsorCampaignRecord record, DateTime date)
    {
        var obligation = record.Terms.Obligations.FirstOrDefault(item => item.Kind == SponsorDeliverableKind.JerseyExposure);
        if (obligation == null || FindProgress(record, obligation.Id) is not { Status: SponsorDeliverableStatus.Pending } progress) return;
        if (date.Date < record.Terms.SignedOn.Date || date.Date > obligation.GraceEndsOn.Date) return;
        if (!TryConfirmedTournament(team, date, out var tournamentId)) return;
        var roster = ActiveStarters(team);
        if (roster.Length < obligation.RequiredPlayers) return;
        if (progress.ExposureDays.Any(item => item.Date.Date == date.Date && item.TournamentId == tournamentId)) return;

        var exposure = new SponsorExposureDay(date.Date, tournamentId, roster.Select(player => player.Id).ToArray());
        var exposures = progress.ExposureDays.Append(exposure).OrderBy(item => item.Date).ToArray();
        var evidence = new SponsorRosterEvidence(Array.Empty<string>(), exposures, true);
        var assessment = SponsorObligationsPolicy.AssessCompletion(record.Terms, obligation,
            progress with { ExposureDays = exposures }, date, evidence, record.PenaltiesSettled);
        if (!assessment.Accepted)
        {
            ReplaceProgress(record, progress with { ExposureDays = exposures });
            _ = SaveDocument(document, out _);
            return;
        }

        var ledger = DataFinances.LedgerOfUserSquad(team);
        if (ledger?.Transactions == null) return;
        var marker = ReceiptMarker(team.Id, record.Terms.Id, obligation.Id, "credit");
        var receipt = FindTransaction(ledger, marker);
        var credit = receipt == null ? assessment.Credit : Math.Max(0, receipt.Amount);
        if (receipt == null && !TryPost(ledger, marker, checked((int)credit))) return;
        ReplaceProgress(record, progress with { ExposureDays = exposures });
        Complete(record, obligation.Id, date, roster.Select(player => player.Id).ToArray(), assessment.Penalty, credit);
        _ = SaveDocument(document, out _);
    }

    private static void SettleMissed(DataTeam team, SponsorObligationsDocument document, SponsorCampaignRecord record)
    {
        var ledger = DataFinances.LedgerOfUserSquad(team);
        if (ledger?.Transactions == null) return;
        foreach (var obligation in record.Terms.Obligations)
        {
            var progress = FindProgress(record, obligation.Id);
            if (progress == null || progress.Status is SponsorDeliverableStatus.Completed or SponsorDeliverableStatus.Missed) continue;
            var marker = ReceiptMarker(team.Id, record.Terms.Id, obligation.Id, "missed");
            var receipt = FindTransaction(ledger, marker);
            var penalty = receipt != null
                ? Math.Max(0, -(long)receipt.Amount)
                : SponsorObligationsPolicy.MissedPenalty(record.Terms, record.PenaltiesSettled, Math.Max(0, ledger.Get(BudgetType.MARKETING)));
            if (receipt == null && penalty > 0 && !TryPost(ledger, marker, checked((int)-penalty))) continue;
            record.PenaltiesSettled = Math.Min(record.Terms.PenaltyCap, record.PenaltiesSettled + penalty);
            ReplaceProgress(record, progress with { Status = SponsorDeliverableStatus.Missed, SettledPenalty = penalty });
            if (!SaveDocument(document, out _)) return;
        }
        CloseIfSettled(record);
        _ = SaveDocument(document, out _);
    }

    private static bool TryPost(BudgetLedger ledger, string marker, int amount)
    {
        if (ledger.Transactions == null || amount == 0) return false;
        if (FindTransaction(ledger, marker) != null) return true;
        var previousBalance = ledger.Get(BudgetType.MARKETING);
        if (amount < 0 && previousBalance < -(long)amount) return false;
        try
        {
            var transaction = new DataTransaction(amount, FinanceType.SPONSOR, BudgetType.MARKETING, marker, ledger.Transactions);
            ledger.Add(BudgetType.MARKETING, amount);
            ledger.Transactions.Add(transaction);
            return true;
        }
        catch
        {
            var receipt = FindTransaction(ledger, marker);
            if (receipt != null) ledger.Transactions.Remove(receipt);
            var change = (long)previousBalance - ledger.Get(BudgetType.MARKETING);
            if (change is >= int.MinValue and <= int.MaxValue && change != 0)
            {
                try { ledger.Add(BudgetType.MARKETING, (int)change); }
                catch { }
            }
            return false;
        }
    }

    private static DataTransaction? FindTransaction(BudgetLedger ledger, string marker)
    {
        var transactions = ledger.Transactions;
        if (transactions == null) return null;
        for (var index = 0; index < transactions.Count; index++)
        {
            var transaction = transactions[index];
            if (transaction.Description == marker) return transaction;
        }
        return null;
    }

    private static void Complete(SponsorCampaignRecord record, string obligationId, DateTime date, string[] participants, long penalty, long credit)
    {
        var state = FindProgress(record, obligationId);
        if (state == null || state.Status is SponsorDeliverableStatus.Completed or SponsorDeliverableStatus.Missed) return;
        state = state with
        {
            Status = SponsorDeliverableStatus.Completed,
            CompletedOn = date.Date,
            ParticipantIds = participants.Distinct(StringComparer.Ordinal).Take(5).ToArray(),
            SettledCredit = Math.Max(0, credit),
            SettledPenalty = Math.Max(0, penalty)
        };
        ReplaceProgress(record, state);
        record.PenaltiesSettled = Math.Min(record.Terms.PenaltyCap, record.PenaltiesSettled + state.SettledPenalty);
        CloseIfSettled(record);
    }

    private static void CloseIfSettled(SponsorCampaignRecord record)
    {
        if (record.Progress.All(state => state.Status is SponsorDeliverableStatus.Completed or SponsorDeliverableStatus.Missed))
            record.Closed = true;
    }

    private static bool HasOtherCommitment(string teamId, string obligationId, DateTime date)
    {
        if (!SponsorObligationsStore.TryRead(out var document, out _)) return true;
        return document.Campaigns.Any(campaign => !campaign.Closed && campaign.Terms.TeamId == teamId &&
            campaign.Progress.Any(state => state.ObligationId != obligationId && state.Status == SponsorDeliverableStatus.Scheduled &&
                state.ScheduledOn?.Date == date.Date && campaign.Terms.Obligations.Any(item => item.Id == state.ObligationId &&
                    item.Kind != SponsorDeliverableKind.JerseyExposure)));
    }

    private static bool HasTournamentConflict(DataTeam team, DateTime date) =>
        DataTournaments.GetTeamTournamentClashOnDate(team.Id, new Il2CppSystem.DateTime(date.Date.Ticks)) != DataTournaments.TournamentDateClash.None;

    private static bool TryConfirmedTournament(DataTeam team, DateTime date, out string tournamentId)
    {
        tournamentId = "";
        if (DataTournaments.GetTeamTournamentClashOnDate(team.Id, new Il2CppSystem.DateTime(date.Ticks)) != DataTournaments.TournamentDateClash.Confirmed)
            return false;
        var tournaments = DataTournaments.GetByDateRange(
            new Il2CppSystem.DateTime(date.AddDays(-60).Ticks),
            new Il2CppSystem.DateTime(date.AddDays(1).Ticks),
            null);
        if (tournaments == null) return false;
        var count = tournaments.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTournament>>().Count;
        for (var index = 0; index < count; index++)
        {
            var tournament = tournaments[index];
            if (tournament == null || !Rules.Registered(tournament, team) ||
                date < new DateTime(tournament.DateStart.Ticks).Date || date > new DateTime(tournament.DateEnd.Ticks).Date) continue;
            if (DataTournaments.ClassifyTournamentDateForTeam(tournament, team.Id,
                    new Il2CppSystem.DateTime(date.Date.Ticks)) != DataTournaments.TournamentDateClash.Confirmed) continue;
            tournamentId = tournament.Id;
            return !string.IsNullOrWhiteSpace(tournamentId);
        }
        return false;
    }

    private static DataPlayer[] ActiveStarters(DataTeam team)
    {
        var roster = team.GetMainSquadPlayers();
        if (roster == null) return Array.Empty<DataPlayer>();
        var count = Math.Min(roster.Count, 5);
        var players = new List<DataPlayer>(count);
        for (var index = 0; index < count; index++)
        {
            var player = roster[index];
            if (player?.PhysicalStatus?.CurrentStatus != PhysicalStatusType.Active || string.IsNullOrWhiteSpace(player.Id)) return Array.Empty<DataPlayer>();
            players.Add(player);
        }
        return players.Count == 5 ? players.ToArray() : Array.Empty<DataPlayer>();
    }

    private static (string? Name, bool IsNative) ContractedSponsor(DataTeam team)
    {
        var sponsors = DataSponsors.List;
        if (sponsors == null) return (null, false);
        var count = sponsors.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataSponsor>>().Count;
        for (var index = 0; index < count; index++)
        {
            var sponsor = sponsors[index];
            var teams = sponsor?.ContracetTeams;
            if (sponsor == null || teams == null || string.IsNullOrWhiteSpace(sponsor.Name)) continue;
            var teamCount = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<string>>().Count;
            for (var teamIndex = 0; teamIndex < teamCount; teamIndex++)
                if (teams[teamIndex] == team.Id)
                    return (new string(sponsor.Name.Where(character => !char.IsControl(character)).Take(80).ToArray()).Trim(), true);
        }
        return (null, false);
    }

    private static SponsorCampaignRecord? FindActive(SponsorObligationsDocument document, string teamId) =>
        document.Campaigns.LastOrDefault(campaign => !campaign.Closed && campaign.Terms.TeamId == teamId);

    private static SponsorObligationProgress? FindProgress(SponsorCampaignRecord record, string id) =>
        record.Progress.FirstOrDefault(state => state.ObligationId == id);

    private static void ReplaceProgress(SponsorCampaignRecord record, SponsorObligationProgress progress)
    {
        var updated = record.Progress.ToArray();
        var index = Array.FindIndex(updated, item => item.ObligationId == progress.ObligationId);
        if (index < 0) return;
        updated[index] = progress;
        record.Progress = updated;
    }

    private static bool SaveDocument(SponsorObligationsDocument document, out string? error) =>
        SponsorObligationsStore.TryWrite(document, out error);

    private static string? Save(SponsorObligationsDocument document, string russian, string english) =>
        SaveDocument(document, out var error) ? null : Error(russian, english, error);

    private static string Error(string russian, string english, string? error) =>
        UiText.T(russian, english) + error;

    private static string TranslatePolicyReason(string reason) => reason switch
    {
        "The required number of roster players did not take part." => UiText.T("не набрано нужное число игроков.", "not enough roster players took part."),
        "The required official match exposure has not been recorded." => UiText.T("не записаны официальные игровые дни.", "official match-day exposure is incomplete."),
        "The delivery window has ended." => UiText.T("льготный срок закончился.", "the grace period has ended."),
        _ => UiText.T("проверь дату и состав участников.", "check the date and participating roster.")
    };

    private static SponsorForecast EmptyForecast() => new(0, 0, 0, 0, "", DateTime.MinValue);

    private static string ReceiptMarker(string teamId, string campaignId, string obligationId, string kind)
    {
        var raw = $"{teamId}|{campaignId}|{obligationId}|{kind}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
        return $"DRSPONSOR|{kind}|{hash[..24]}";
    }
}

internal static class SponsorObligationsForecast
{
    internal static SponsorForecast Build(DataTeam team, DateTime start, int days = 90) =>
        SponsorObligationsService.Forecast(team, start, days);
}
