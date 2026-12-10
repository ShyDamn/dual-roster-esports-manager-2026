using System.Text.Json;

namespace DualRoster.EventLoans;

internal static class EventLoanFile
{
    private const int MaxBytes = 1024 * 1024;

    internal static Dictionary<string, EventLoanTerm> Read(string path)
    {
        if (!File.Exists(path)) return new(StringComparer.Ordinal);
        RequireOrdinaryFile(path);
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxBytes) throw new InvalidDataException("Event loan data exceeds 1 MB.");
        var rows = JsonSerializer.Deserialize<Dictionary<string, EventLoanTerm>>(stream);
        if (rows == null || rows.Any(row => row.Value is not { IsValid: true } || row.Key != row.Value.OfferId))
            throw new InvalidDataException("Invalid tournament loan terms.");
        return rows;
    }

    internal static void Write(string path, Dictionary<string, EventLoanTerm> rows)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(rows);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Event loan data exceeds 1 MB.");
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        if (File.Exists(path)) RequireOrdinaryFile(path);
        var staged = Path.Combine(directory, "event-loans-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(staged, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(staged)) File.Delete(staged);
        }
    }

    private static void RequireOrdinaryFile(string path)
    {
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
            throw new InvalidDataException("Expected an ordinary event loan data file.");
    }
}
