namespace DualRoster.EventLoans;

internal sealed class EventLoanBook
{
    private static string? _activePath;
    private static EventLoanBook? _active;
    private readonly string _path;
    private Dictionary<string, EventLoanTerm> _terms;

    private EventLoanBook(string path, Dictionary<string, EventLoanTerm> terms) => (_path, _terms) = (path, terms);

    internal static EventLoanBook? Active()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrEmpty(slot) || !slot.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '-' or '_'))
            return null;
        var path = Path.Combine(MessagePackStorage.PATH, slot, "DualRoster", $"event-loans-{GlobalValues.WorldSeed}.json");
        if (_activePath == path) return _active;
        _activePath = path;
        _active = null;
        try { return _active = new(path, EventLoanFile.Read(path)); }
        catch (Exception error) when (error is IOException or System.Text.Json.JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            Plugin.Logger.LogWarning($"Could not read tournament loans for this career: {error.Message}");
            return null;
        }
    }

    internal EventLoanTerm? Find(ContractOffer? offer)
    {
        if (offer is not { TypeContract: TypeContract.LOAN, Id.Length: > 0 } ||
            !_terms.TryGetValue(offer.Id, out var term) ||
            !term.MatchesOffer(offer.Id, offer.UserId, EffectiveOwner(offer), EffectiveBorrower(offer)))
            return null;
        return term;
    }

    internal EventLoanTerm[] SignedLoans() => _terms.Values.Where(term => term.SignedStart > 0).ToArray();

    internal bool Save(EventLoanTerm term)
    {
        if (!term.IsValid) return false;
        if (_terms.TryGetValue(term.OfferId, out var previous) && previous == term) return true;
        var rows = new Dictionary<string, EventLoanTerm>(_terms, StringComparer.Ordinal) { [term.OfferId] = term };
        return Replace(rows);
    }

    internal bool Remove(ContractOffer? offer)
    {
        if (Find(offer) is not { } term || term.SignedStart != 0) return true;
        var rows = new Dictionary<string, EventLoanTerm>(_terms, StringComparer.Ordinal);
        rows.Remove(term.OfferId);
        return Replace(rows);
    }

    private bool Replace(Dictionary<string, EventLoanTerm> rows)
    {
        try
        {
            EventLoanFile.Write(_path, rows);
            _terms = rows;
            return true;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Plugin.Logger.LogWarning($"Could not save tournament loan terms: {error.Message}");
            return false;
        }
    }

    internal static string EffectiveBorrower(ContractOffer offer) =>
        offer.ToAcademy && DataTeams.Get(offer.TeamInput) is { IsAcademy: false } club
            ? club.GetAcademyTeam()?.Id ?? offer.TeamInput
            : offer.TeamInput;

    internal static string EffectiveOwner(ContractOffer offer) => string.IsNullOrEmpty(offer.TeamOutput)
        ? DataPlayers.Get(offer.UserId)?.TeamId ?? ""
        : offer.TeamOutput;
}
