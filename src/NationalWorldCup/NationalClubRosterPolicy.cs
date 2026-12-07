namespace DualRoster.NationalWorldCup;

internal enum NationalClubEligibility
{
    Eligible,
    MissingFiveStarters,
    DuplicateStarter,
    UnknownCountry,
    MixedNationalities
}

internal sealed record NationalClubPlayer(string Id, string? Country);
internal sealed record NationalClubRoster(string? HomeCountry, IReadOnlyList<NationalClubPlayer> Starters);

internal static class NationalClubRosterPolicy
{
    private const int RequiredStarters = 5;

    internal static NationalClubEligibility Evaluate(NationalClubRoster roster,
        IReadOnlySet<string> knownCountries, Func<string, string> canonicalize)
    {
        if (roster.Starters.Count != RequiredStarters) return NationalClubEligibility.MissingFiveStarters;
        if (roster.Starters.Any(player => string.IsNullOrWhiteSpace(player.Id)) ||
            roster.Starters.Select(player => player.Id).Distinct(StringComparer.Ordinal).Count() != RequiredStarters)
            return NationalClubEligibility.DuplicateStarter;

        var home = Known(roster.HomeCountry, knownCountries, canonicalize);
        if (home == null) return NationalClubEligibility.UnknownCountry;

        var nationalities = new string[RequiredStarters];
        for (var index = 0; index < RequiredStarters; index++)
        {
            var country = Known(roster.Starters[index].Country, knownCountries, canonicalize);
            if (country == null) return NationalClubEligibility.UnknownCountry;
            nationalities[index] = country;
        }
        return nationalities.All(country => string.Equals(country, home, StringComparison.OrdinalIgnoreCase))
            ? NationalClubEligibility.Eligible : NationalClubEligibility.MixedNationalities;
    }

    internal static bool CanAutoSelect(bool isEwc, bool isPlayerTeam, bool alreadyRegistered, bool eligible) =>
        !isEwc || (alreadyRegistered ? true : !isPlayerTeam && eligible);

    internal static bool IsEwcTournamentIdentity(string? id, string? name)
    {
        var candidateId = id?.Trim() ?? "";
        if (candidateId.StartsWith("dr-calendar-", StringComparison.OrdinalIgnoreCase) &&
            candidateId.Contains("-ewc-", StringComparison.OrdinalIgnoreCase)) return true;

        var candidateName = NormalizeName(name);
        if (string.Equals(candidateName, "Dominion Pro Circuit", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(candidateName, "Esports World Cup", StringComparison.OrdinalIgnoreCase)) return true;

        const string prefix = "Esports World Cup ";
        return candidateName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            candidateName.Length == prefix.Length + 4 &&
            int.TryParse(candidateName.AsSpan(prefix.Length), out var year) && year is >= 2020 and <= 2100;
    }

    private static string? Known(string? country, IReadOnlySet<string> knownCountries, Func<string, string> canonicalize)
    {
        if (string.IsNullOrWhiteSpace(country)) return null;
        var canonical = canonicalize(country.Trim())?.Trim();
        return string.IsNullOrEmpty(canonical) || !knownCountries.Contains(canonical) ? null : canonical;
    }

    private static string NormalizeName(string? value) => string.Join(" ", (value ?? "").Split((char[]?)null,
        StringSplitOptions.RemoveEmptyEntries));
}
