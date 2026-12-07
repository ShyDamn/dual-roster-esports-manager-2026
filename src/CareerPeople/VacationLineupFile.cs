using System.Text.Json;

namespace DualRoster.CareerPeople;

internal static class VacationLineupFile
{
    internal static Dictionary<string, VacationLineup> Load(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length > 16_384)
            return new Dictionary<string, VacationLineup>(StringComparer.Ordinal);
        using var input = File.OpenRead(path);
        var plans = JsonSerializer.Deserialize<Dictionary<string, VacationLineup>>(input);
        return plans?.Where(entry => entry.Value != null && entry.Value.IsValid())
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal)
            ?? new Dictionary<string, VacationLineup>(StringComparer.Ordinal);
    }

    internal static void Save(string path, Dictionary<string, VacationLineup> plans)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = File.Create(temporary)) JsonSerializer.Serialize(output, plans);
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
