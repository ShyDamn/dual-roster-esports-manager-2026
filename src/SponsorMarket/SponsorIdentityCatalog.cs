namespace DualRoster.SponsorMarket;

internal sealed record SponsorIdentity(string StockName, string Name, string Country);

internal sealed class SponsorIdentityCatalog
{
    private readonly Dictionary<string, SponsorIdentity> _entries = new(StringComparer.Ordinal);

    internal SponsorIdentityCatalog(TextReader rows)
    {
        while (rows.ReadLine() is { } row)
        {
            var fields = row.Split('\t');
            if (fields.Length != 4 || fields.Take(3).Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("Invalid sponsor identity catalog row.");
            var country = fields[3] == "-" ? "" : fields[3];
            _entries.Add(fields[0], new SponsorIdentity(fields[1], fields[2], country));
        }
    }

    internal SponsorIdentity? Find(string? id, string? name)
    {
        if (id == null || name == null || !_entries.TryGetValue(id, out var identity)) return null;
        return name.Equals(identity.StockName, StringComparison.OrdinalIgnoreCase) ||
            name.Equals(identity.Name, StringComparison.OrdinalIgnoreCase) ? identity : null;
    }
}
