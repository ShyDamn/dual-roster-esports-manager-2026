using System.Globalization;

namespace DualRoster.ScoutAssignments;

internal static class ScoutAssignmentFile
{
    internal static ScoutAssignment Load(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length > 1024)
            return ScoutAssignment.Unrestricted;

        var values = File.ReadAllLines(path);
        return values.Length == 3 &&
               int.TryParse(values[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minimum) &&
               int.TryParse(values[2], NumberStyles.None, CultureInfo.InvariantCulture, out var maximum) &&
               ScoutAssignment.TryCreate(values[0], minimum, maximum, out var assignment)
            ? assignment
            : ScoutAssignment.Unrestricted;
    }

    internal static void Save(string path, ScoutAssignment assignment)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllLines(temporary, new[]
            {
                assignment.Country ?? "",
                assignment.MinimumAge.ToString(CultureInfo.InvariantCulture),
                assignment.MaximumAge.ToString(CultureInfo.InvariantCulture)
            });
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
