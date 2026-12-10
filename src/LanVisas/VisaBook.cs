using System.Text.Json;

namespace DualRoster.LanVisas;

internal sealed class VisaBook
{
    private const int MaxBytes = 256 * 1024;
    private readonly string _path;
    private readonly List<VisaPlanRecord> _records;

    private VisaBook(string path, List<VisaPlanRecord> records)
    {
        _path = path;
        _records = records;
    }

    internal static VisaBook? Open()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrEmpty(slot) || slot.Length > 32 || slot.Any(character => character is < '0' or > '9'))
            return null;
        try
        {
            var path = Path.Combine(MessagePackStorage.PATH, slot, "DualRoster", $"lan-visas-{GlobalValues.WorldSeed}.json");
            if (!File.Exists(path)) return new(path, new());
            using var stream = File.OpenRead(path);
            if (stream.Length > MaxBytes) throw new InvalidDataException("The LAN visa file exceeds its limit.");
            var records = JsonSerializer.Deserialize<List<VisaPlanRecord>>(stream);
            if (records == null || records.Any(item => item == null || item.CaseKey is not { Length: 24 } ||
                    item.NotifiedOn.Year < 2000 || (item.ApprovedOn != null) != (item.ApprovedReserve != null) ||
                    item.ApprovedOn < item.NotifiedOn) ||
                records.Select(item => item.CaseKey).Distinct(StringComparer.Ordinal).Count() != records.Count)
                throw new InvalidDataException("The LAN visa records are malformed.");
            return new(path, records);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Plugin.Logger.LogWarning($"LAN visa state could not be read: {error.Message}");
            return null;
        }
    }

    internal VisaPlanRecord? Find(string key, DateTime today) =>
        _records.Find(item => item.CaseKey == key && item.NotifiedOn.Date <= today.Date);

    internal void Save(VisaPlanRecord record)
    {
        var replace = _records.Where(item => item.CaseKey != record.CaseKey &&
            item.NotifiedOn.Date >= record.NotifiedOn.Date.AddYears(-2)).Append(record).ToList();
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, replace);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, _path, overwrite: true);
            _records.Clear();
            _records.AddRange(replace);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
