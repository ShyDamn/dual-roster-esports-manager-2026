using HarmonyLib;

namespace DualRoster.SponsorMarket;

[HarmonyPatch(typeof(DataSponsors), nameof(DataSponsors.InitializeInternal))]
internal static class AuthenticSponsors
{
    private static readonly Lazy<SponsorIdentityCatalog> Catalog = new(Read);

    private static SponsorIdentityCatalog Read()
    {
        using var stream = typeof(AuthenticSponsors).Assembly.GetManifestResourceStream("DualRoster.SponsorMarket.Identities.tsv")
            ?? throw new InvalidDataException("Sponsor identity catalog is unavailable.");
        using var rows = new StreamReader(stream);
        return new SponsorIdentityCatalog(rows);
    }

    private static void Postfix()
    {
        try
        {
            var catalog = Catalog.Value;
            var sponsors = DataSponsors.List;
            if (sponsors == null) return;
            var count = sponsors.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataSponsor>>().Count;
            for (var index = 0; index < count; index++)
            {
                var sponsor = sponsors[index];
                if (sponsor != null && catalog.Find(sponsor.Id, sponsor.Name) is { } identity)
                    Apply(sponsor, identity);
            }
        }
        catch (Exception ex) { Plugin.Logger.LogWarning($"Failed to apply authentic sponsor names: {ex.Message}"); }
    }

    private static void Apply(DataSponsor sponsor, SponsorIdentity identity)
    {
        var oldName = sponsor.Name;
        if (!string.Equals(oldName, identity.Name, StringComparison.Ordinal))
        {
            sponsor.Name = identity.Name;
            if (string.Equals(sponsor.Nick, oldName, StringComparison.OrdinalIgnoreCase)) sponsor.Nick = identity.Name;
            if (!string.IsNullOrEmpty(sponsor.Description))
                sponsor.Description = sponsor.Description.Replace(oldName, identity.Name, StringComparison.Ordinal);
        }
        if (identity.Country.Length > 0 && !string.Equals(sponsor.Country, identity.Country, StringComparison.Ordinal))
            sponsor.Country = identity.Country;
    }
}
