using DualRoster.Bounty;
using DualRoster.ClubManagement;
using DualRoster.Shared;
using DualRoster.SponsorObligations;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace DualRoster.MapRotation;

internal static class MapRotationService
{
    internal static readonly int[] EnumMaps = Enum.GetValues<MapType>().Select(map => (int)map).ToArray();
    internal static int[] ActivePool => GlobalValues.MapPool?.Select(map => (int)map).ToArray() ?? Array.Empty<int>();
    internal static int[] SupportedPool => GlobalValues.AllMaps?.Select(map => (int)map).ToArray() ?? Array.Empty<int>();
    internal static DateTime Today => AcademyOperations.Today;
    internal static int Cost(DataTeam team) => team.IsAcademy ? 3_500 : 7_000;
    private const int SettlingDays = 28;

    internal static MapRotationState? State()
    {
        var main = GlobalValues.DataTeam;
        if (main == null) return null;
        var state = MapRotationBook.Read(main.Id);
        if (state?.Rotation == null) return state;
        if (state.Rotation.Announced > Today)
            return state with { Rotation = null, AppliedOn = null, Camps = Array.Empty<MapCamp>() };
        return state with { Camps = state.Camps.Where(camp => camp.BookedOn <= Today).ToArray() };
    }

    internal static bool CanAnnounce(MapRotationState state) =>
        state.Rotation == null || Today >= state.Rotation.Effective.AddDays(SettlingDays);

    internal static string? Announce(int outgoing, int incoming)
    {
        var state = State();
        if (state == null || !CanAnnounce(state))
            return UiText.T("Сейчас уже запланирована ротация.", "A map rotation is already scheduled.");
        var rotation = RotationPlan.TryCreate(Today, ActivePool, SupportedPool, outgoing, incoming);
        if (rotation == null)
            return UiText.T("Эти карты сейчас нельзя поменять местами.", "These maps cannot be swapped in the current pool.");
        return MapRotationBook.Write(state with { Rotation = rotation, AppliedOn = null, Camps = Array.Empty<MapCamp>() })
            ? null : StorageError;
    }

    internal static string? BookCamp(DataTeam team)
    {
        if (!Rules.IsPlayerTeam(team) || State() is not { Rotation: { } rotation } state)
            return UiText.T("Сначала объявите смену карты.", "Announce a map rotation first.");
        var today = Today;
        if (!rotation.BookingOpen(today) ||
            team.IsDisbanded || MapTrainingEngine.Instance == null || !SupportedPool.Contains(rotation.Incoming))
            return UiText.T("Буткемп по этой ротации уже недоступен.", "Bootcamp for this rotation is no longer available.");
        if (PaidCamp(team, state) != null)
            return UiText.T("Для этого состава буткемп уже оплачен.", "This roster has already booked its bootcamp.");
        if (!Fieldable(team) || PlayerAvailability.Busy(team, MapCamp.Duration + 1))
            return UiText.T("Нужны пять доступных игроков и свободная неделя.", "Five available players and a free week are required.");
        if (Enumerable.Range(1, MapCamp.Duration).Any(day => BountyRuntime.HasScheduledMatch(team, today.AddDays(day))))
            return UiText.T("На этой неделе у состава есть матч Bounty.", "The roster has a Bounty match this week.");
        if (Enumerable.Range(1, MapCamp.Duration).Any(day => SponsorObligationsService.HasRosterCommitment(team, today.AddDays(day))))
            return UiText.T("На этой неделе у состава запланировано мероприятие спонсора.", "The roster has a sponsor commitment this week.");

        var ledger = DataFinances.LedgerOfUserSquad(team);
        var engine = FinancesEventEngine.Instance;
        var cost = Cost(team);
        if (ledger == null || engine == null || ledger.Get(engine.GetBudgetTypeByFinance(FinanceType.SHOP)) < cost)
            return UiText.T("В бюджете состава не хватает средств.", "The roster budget has insufficient funds.");
        var camp = MapCamp.Book(team.Id, rotation.Incoming, today, cost);
        var next = state with { Camps = state.Camps.Where(item => item.TeamId != team.Id).Append(camp).ToArray() };
        if (!MapRotationBook.Write(next)) return StorageError;
        engine.FinanceOperation(-cost, FinanceType.SHOP, Receipt(camp), ledger);
        if (PaidCamp(team, next) != null) return null;
        MapRotationBook.Write(state);
        return UiText.T("Игра не подтвердила оплату буткемпа.", "The game did not confirm the bootcamp payment.");
    }

    internal static MapCamp? PaidCamp(DataTeam team, MapRotationState? state = null)
    {
        var camp = (state ?? State())?.Camps.FirstOrDefault(item => item.TeamId == team.Id);
        if (camp == null || camp.BookedOn > Today) return null;
        var transactions = DataFinances.LedgerOfUserSquad(team)?.Transactions;
        if (transactions == null) return null;
        var receipt = Receipt(camp);
        for (var index = transactions.Count - 1; index >= 0; index--)
        {
            var item = transactions[index];
            if (item != null && item.Amount == -camp.Cost && item.Description == receipt &&
                item.Date.Ticks <= GlobalValues.CurrentDate.Ticks) return camp;
        }
        return null;
    }

    internal static bool IsCampScheduled(DataTeam team, DateTime date) =>
        PaidCamp(team)?.Covers(date) == true;

    internal static bool CanTrainToday(DataTeam team) =>
        IsCampScheduled(team, Today) && Fieldable(team) && !PlayerAvailability.Busy(team, 1);

    private static bool Fieldable(DataTeam team)
    {
        var players = team.GetMainSquadPlayers();
        return players != null && Enumerable.Range(0, players.Count)
            .Count(index => players[index]?.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active) >= 5;
    }

    internal static void TrainToday(DataTeam team)
    {
        var state = State();
        if (state == null || PaidCamp(team, state) is not { } camp || !camp.Covers(Today) ||
            !Fieldable(team) || PlayerAvailability.Busy(team, 1)) return;
        if (team.MapTraining == null) MapTrainingEngine.InitializeMapTraining(team);
        if (team.MapTraining == null) return;
        var map = (MapType)camp.Map;
        team.MapTraining.TryGetValue(map, out var before);
        var session = camp.PlanSession(Today, before);
        if (session == null) return;
        var updated = camp.Record(session);
        if (updated != camp && !MapRotationBook.Write(state with
            { Camps = state.Camps.Select(item => item.Id == camp.Id ? updated : item).ToArray() })) return;
        team.MapTraining[map] = Math.Max(before, session.MasteryAfter);
    }

    internal static bool HoldsNativeRotation() => State() is { Rotation: { } rotation } &&
        Today < rotation.Effective.AddDays(SettlingDays);

    internal static void ApplyDue()
    {
        if (State() is not { Rotation: { } rotation } state || !rotation.IsEffective(Today) ||
            Today >= rotation.Effective.AddDays(SettlingDays) ||
            rotation.After.Any(map => !SupportedPool.Contains(map))) return;
        var active = ActivePool;
        if (!active.SequenceEqual(rotation.Before)) return;
        var before = GlobalValues.MapPool;
        var changed = ToNative(rotation.After);
        if (state.AppliedOn == null || state.AppliedOn > Today)
        {
            if (!MapRotationBook.Write(state with { AppliedOn = Today })) return;
            GlobalValues.MapPool = changed;
            NotifyRotation(before, changed);
            return;
        }
        GlobalValues.MapPool = changed;
    }

    internal static Il2CppStructArray<MapType> ToNative(IReadOnlyList<int> maps)
    {
        var result = new Il2CppStructArray<MapType>(maps.Count);
        for (var index = 0; index < maps.Count; index++) result[index] = (MapType)maps[index];
        return result;
    }

    private static void NotifyRotation(Il2CppStructArray<MapType> previous, Il2CppStructArray<MapType> changed)
    {
        var mail = new DataEmail(EmailAuthorFactory.CreateNews(NewsSource.EMTV), false, new MapPoolContent(changed, previous));
        DataEmailBuilder.WithSubject(mail, UiText.T("Обновление пула карт", "Active map pool updated"));
        DataEmails.Add(mail);
    }

    private static string Receipt(MapCamp camp) => "Dual Roster · Map bootcamp · " + camp.Id;
    internal static string StorageError => UiText.T("Не удалось сохранить план в этой карьере.", "The plan could not be saved in this career.");
}
