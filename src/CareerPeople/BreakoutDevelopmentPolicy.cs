namespace DualRoster.CareerPeople;

internal readonly record struct BreakoutEvidence(int Age, float Potential, int Series, int Maps, int Opponents,
    int RecentImpactSeries, int StrongEventSeries, int Mvps, int Rounds, int Kills, int Deaths);

internal readonly record struct BreakoutReward(TalentReward Skill, float WeaponProgressFraction,
    float ReactionProgressFraction, float ClutchProgressFraction);

internal static class BreakoutDevelopmentPolicy
{
    internal const int ObservationDays = 90;
    internal const int MonthlyLimit = 2;

    internal static bool CanAccelerate(int age, float potential) => age is >= 16 and <= 19 && potential is >= .86f and <= 1f;

    internal static bool HasImpact(int kills, int deaths, int rounds) =>
        rounds > 0 && deaths > 0 && kills >= .75f * rounds && kills >= 1.20f * deaths;

    internal static BreakoutReward Assess(BreakoutEvidence form)
    {
        if (!CanAccelerate(form.Age, form.Potential) || form.Series < 8 || form.Maps < 12 || form.Opponents < 6 ||
            form.RecentImpactSeries < 2 || form.Rounds < 180 || !HasImpact(form.Kills, form.Deaths, form.Rounds)) return default;

        var dominantInAcademy = form.Series >= 10 && form.Mvps >= 3 &&
            form.Kills >= .79f * form.Rounds && form.Kills >= 1.30f * form.Deaths;
        return form.StrongEventSeries >= 3 || dominantInAcademy
            ? new BreakoutReward(new TalentReward(4, .04f), .025f, .018f, .02f)
            : default;
    }
}
