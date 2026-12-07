namespace DualRoster.ClubBranding;

internal readonly record struct ClubLogoKeys(string Id, string? Name, string? Nick, string? LogoKey)
{
    internal HashSet<string> UniqueFallbacks(IEnumerable<ClubLogoKeys> teams)
    {
        var own = new HashSet<string>(Aliases().OfType<string>().Where(alias => alias.Length != 0), StringComparer.OrdinalIgnoreCase) { Id };
        foreach (var other in teams)
        {
            if (other.Id == Id) continue;
            own.ExceptWith(other.Aliases().OfType<string>());
            own.Remove(other.Id);
        }
        return own;
    }

    private string?[] Aliases() => new[] { Name, Nick, LogoKey };
}
