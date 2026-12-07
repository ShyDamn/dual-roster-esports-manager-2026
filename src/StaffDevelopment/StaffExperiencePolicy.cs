using System.Numerics;

namespace DualRoster.StaffDevelopment;

internal readonly struct WorkMonth
{
    private readonly int _first;
    private readonly int _end;
    internal int Length => _end - _first;

    internal WorkMonth(DateOnly boundary)
    {
        if (boundary.Day != 1) throw new ArgumentOutOfRangeException(nameof(boundary));
        _first = boundary.AddMonths(-1).DayNumber;
        _end = boundary.DayNumber;
    }

    internal uint Absence(DateOnly starts, int duration) => Days(starts.DayNumber, (long)starts.DayNumber + duration);

    internal int DaysWorked(DateOnly starts, DateOnly ends, uint absences) =>
        BitOperations.PopCount(Days(starts.DayNumber, ends.DayNumber) & ~absences);

    private uint Days(int from, long until)
    {
        var start = Math.Max(from, _first) - _first;
        var count = (int)Math.Min(until, _end) - _first - start;
        return count <= 0 ? 0 : ((1u << count) - 1) << start;
    }
}

internal static class StaffExperiencePolicy
{
    internal static float Potential(string id, int skill, float productivity, float maximum)
    {
        // Staff have no native potential field. Productivity is a native personal
        // attribute outside the set developed here; the remaining variance is stable by skill and ID.
        var hash = 2166136261u;
        foreach (var letter in id) hash = unchecked((hash ^ letter) * 16777619u);
        hash = unchecked((hash ^ (uint)skill) * 16777619u);
        var fraction = (hash >> 8) / 16777215f;
        return MathF.Min(maximum, 14f + Math.Clamp(productivity, 0f, 20f) * .2f + fraction * 2f);
    }

    internal static float Target(float value, float potential, int daysWorked, int monthLength, bool manager)
    {
        if (daysWorked < 14 || !float.IsFinite(value) || !float.IsFinite(potential) || value >= potential) return value;
        var attendance = Math.Min(daysWorked, monthLength) / (float)monthLength;
        var headroom = Math.Clamp((potential - value) / 4f, .45f, 1f);
        return Math.Min(potential, value + (manager ? .30f : .24f) * attendance * headroom);
    }
}
