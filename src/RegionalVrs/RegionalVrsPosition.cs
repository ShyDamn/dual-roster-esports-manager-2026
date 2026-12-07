namespace DualRoster.RegionalVrs;

internal readonly record struct RegionalVrsPosition(VrsRegion Region, int WorldRank, int RegionalRank)
{
    internal static RegionalVrsPosition? Find(string teamId, IEnumerable<RegionalRoster> standings)
    {
        var ranked = standings.OrderBy(team => team.Standing).ThenBy(team => team.Id, StringComparer.Ordinal).ToArray();
        var team = ranked.FirstOrDefault(entry => entry.Id == teamId);
        if (team == null) return null;

        var regionalRank = ranked.Count(entry => entry.Region == team.Region && entry.Standing < team.Standing) + 1;
        return new RegionalVrsPosition(team.Region, team.Standing, regionalRank);
    }
}
