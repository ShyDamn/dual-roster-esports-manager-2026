namespace DualRoster.CareerPeople;

internal readonly record struct EmergingTalentProfile(float Skill, float MainWeapon, float OtherWeapon,
    float Pistol, float Reaction, float Creativity, float Clutch, float Tactics, float Grenades,
    float StressResistance, float Eyesight, float Teamwork, float Potential);

internal static class EmergingTalentPolicy
{
    internal const int WaitingDays = 330;

    internal static bool IsCandidate(int age, float potential) =>
        age is >= 15 and <= 17 && potential is >= .70f and <= 1f;

    internal static bool CanPrepareOn(int day, int? previousDay) => day > 0 &&
        (previousDay is not { } earlier || earlier > day || day - earlier >= WaitingDays);

    internal static EmergingTalentProfile Profile(int worldSeed, string playerId)
    {
        var hash = unchecked((uint)worldSeed ^ 2166136261u);
        foreach (var character in playerId)
            hash = unchecked((hash ^ character) * 16777619u);
        var individual = (hash % 100) / 99f;

        return new(.90f + .035f * individual, .93f + .045f * individual, .56f + .05f * individual,
            .78f + .06f * individual, .90f + .055f * individual, .73f + .07f * individual,
            .84f + .07f * individual, .69f + .08f * individual, .65f + .07f * individual,
            .70f + .08f * individual, .81f + .07f * individual, .79f + .08f * individual,
            .94f + .04f * individual);
    }

    internal static float ApplyFloor(float current, float floor, float minimum, float maximum)
    {
        var range = maximum - minimum;
        if (!float.IsFinite(current) || !float.IsFinite(range) || range <= 0f || floor is < 0f or > 1f || !float.IsFinite(floor))
            return current;
        return Math.Max(current, minimum + floor * range);
    }
}
