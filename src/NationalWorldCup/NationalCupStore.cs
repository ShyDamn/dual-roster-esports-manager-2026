using System.Text.Json;

namespace DualRoster.NationalWorldCup;

internal sealed record NationalCupEdition(string TournamentId, string[] Nominees, bool? Released, NationalCupRoster[] Rosters,
    Dictionary<string, string>? ClubsAtCallUp = null);
internal sealed record NationalCupRoster(string TeamId, string Country, string[] Players);

internal sealed class NationalCupStore
{
    private const int MaximumStateBytes = 1024 * 1024;
    private readonly string _path;
    private readonly Dictionary<string, NationalCupEdition> _editions;

    private NationalCupStore(string path, Dictionary<string, NationalCupEdition> editions)
    {
        _path = path;
        _editions = editions;
    }

    internal static NationalCupStore? Open()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrEmpty(slot) || slot.Any(ch => ch is < '0' or > '9')) return null;
        var path = Path.Combine(MessagePackStorage.PATH, slot, "DualRoster", $"enc-{GlobalValues.WorldSeed}.json");
        if (!File.Exists(path)) return new(path, new(StringComparer.Ordinal));
        using var stream = File.OpenRead(path);
        if (stream.Length > MaximumStateBytes) throw new InvalidDataException("ENC state exceeds the size limit.");
        var editions = JsonSerializer.Deserialize<Dictionary<string, NationalCupEdition>>(stream)
            ?? throw new InvalidDataException("Missing ENC state.");
        return new(path, editions);
    }

    internal IEnumerable<NationalCupEdition> Editions => _editions.Values;

    internal NationalCupEdition? Get(string id) => _editions.GetValueOrDefault(id);

    internal void Write(NationalCupEdition record)
    {
        var updated = new Dictionary<string, NationalCupEdition>(_editions, StringComparer.Ordinal)
        {
            [record.TournamentId] = record
        };
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, updated);
                stream.Flush(true);
            }
            File.Move(temporary, _path, overwrite: true);
            _editions[record.TournamentId] = record;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
