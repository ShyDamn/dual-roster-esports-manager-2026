using System.Text.Json;

namespace DualRoster.StaffDevelopment;

internal sealed record StaffSkillTarget(int Skill, float Value);

internal sealed record StaffCareerReward(string StaffId, string TeamId, int Joined, StaffSkillTarget[] Skills);

internal sealed record StaffMonthPlan(int Boundary, StaffCareerReward[] Rewards);

internal sealed class StaffMonthJournal
{
    private readonly string _path;

    internal StaffMonthJournal(string path) => _path = path;

    internal StaffMonthPlan ReadOrCreate(int boundary, Func<StaffMonthPlan> prepare)
    {
        if (File.Exists(_path))
        {
            using var input = File.OpenRead(_path);
            if (input.Length > 8_000_000) throw new InvalidDataException("Staff development plan exceeds its size limit.");
            var saved = JsonSerializer.Deserialize<StaffMonthPlan>(input);
            if (saved?.Boundary == boundary && saved.Rewards != null) return saved;
        }

        // Absolute attribute targets make the same month safe to apply after a retry or backup load.
        var next = prepare();
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = File.Open(temporary, FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(output, next);
            File.Move(temporary, _path, true);
        }
        finally { File.Delete(temporary); }
        return next;
    }
}
