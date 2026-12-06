namespace DualRoster.CareerPeople;

internal enum RestReason { None, Schedule, LowMorale }

internal static class RestPolicy
{
    internal const int ObservationDays = 14;
    internal const int DaysOff = 3;
    internal const int ReplyDays = 6;
    internal const int SearchDays = 14;
    internal const int PlayerCooldownDays = 35;
    internal const int RosterCooldownDays = 10;

    internal static RestReason Assess(int series, int recentSeries, int lanDestinations, bool lowMorale)
    {
        var load = series + Math.Max(0, lanDestinations - 1) * 2;
        if (lowMorale && series >= 3) return RestReason.LowMorale;
        return series >= 4 && (load >= 8 || recentSeries >= 4) ? RestReason.Schedule : RestReason.None;
    }

    internal static DateTime? FindGap(DateTime today, Func<DateTime, bool> blocked)
    {
        var freeDays = 0;
        for (var offset = 0; offset < SearchDays + DaysOff - 1; offset++)
        {
            var date = today.Date.AddDays(offset);
            freeDays = blocked(date) ? 0 : freeDays + 1;
            if (freeDays == DaysOff) return date.AddDays(1 - DaysOff);
        }
        return null;
    }
}

internal readonly record struct TalentEvidence(int Age, int LowerTierSeries, int UpperTierSeries,
    int LowerTierMvp, int UpperTierMvp, int DistinctOpponents);

internal readonly record struct TalentReward(int Reputation, float SkillProgressFraction);

internal static class TalentPolicy
{
    internal static TalentReward Assess(TalentEvidence evidence)
    {
        if (evidence.Age is < 16 or > 22 || evidence.DistinctOpponents < 4) return default;
        if (evidence.UpperTierSeries >= 5 && evidence.UpperTierMvp >= 2) return new(2, .015f);
        if (evidence.LowerTierSeries >= 6 && evidence.LowerTierMvp >= 2) return new(1, .010f);
        return default;
    }

    internal static float SkillAfterReward(float skill, float ceilingFraction, float minimum, float maximum, TalentReward reward)
    {
        var range = maximum - minimum;
        var progress = reward.SkillProgressFraction;
        if (!float.IsFinite(range) || range <= 0f || !float.IsFinite(skill) || skill < minimum ||
            !float.IsFinite(ceilingFraction) || ceilingFraction is < 0f or > 1f ||
            !float.IsFinite(progress) || progress is <= 0f or > 1f) return skill;

        var ceiling = minimum + ceilingFraction * range;
        return skill < ceiling ? Math.Min(ceiling, skill + progress * range) : skill;
    }

    internal static float BalancedWonderkidProbability(float original, int activePlayers, int upToAge20,
        int highPotentialUpToAge20, int owedReplacements)
    {
        if (owedReplacements <= 0 || activePlayers < 100 || original is < 0f or > .15f) return original;
        if (upToAge20 >= activePlayers * .10f && highPotentialUpToAge20 >= Math.Max(2, activePlayers / 200)) return original;
        return Math.Min(.15f, Math.Max(original * 1.30f, original + .005f));
    }
}
