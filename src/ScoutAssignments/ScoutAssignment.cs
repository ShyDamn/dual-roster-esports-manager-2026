namespace DualRoster.ScoutAssignments;

internal readonly record struct ScoutAssignment
{
    private ScoutAssignment(string country, int minimumAge, int maximumAge)
    {
        Country = country;
        MinimumAge = minimumAge;
        MaximumAge = maximumAge;
    }

    internal static ScoutAssignment Unrestricted => default;
    internal string? Country { get; }
    internal int MinimumAge { get; }
    internal int MaximumAge { get; }
    internal bool HasCountry => !string.IsNullOrEmpty(Country);
    internal bool IsRestricted => HasCountry || MinimumAge > 0 || MaximumAge > 0;

    internal static bool TryCreate(string? country, int minimumAge, int maximumAge, out ScoutAssignment assignment)
    {
        assignment = Unrestricted;
        if (minimumAge < 0 || maximumAge < 0 || maximumAge != 0 && maximumAge < minimumAge)
            return false;

        country = country?.Trim() ?? "";
        if (country.Length > 128 || country.Any(char.IsControl))
            return false;

        if (country.Length != 0 || minimumAge > 0 || maximumAge > 0)
            assignment = new ScoutAssignment(country, minimumAge, maximumAge);
        return true;
    }

    internal bool Matches(string? country, int age, Func<string, string, bool> sameCountry) =>
        age >= MinimumAge && (MaximumAge == 0 || age <= MaximumAge) &&
        (!HasCountry || !string.IsNullOrWhiteSpace(country) && sameCountry(Country!, country));
}
