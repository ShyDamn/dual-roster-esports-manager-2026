using NativePlayers = Il2CppSystem.Collections.Generic.Dictionary<string, DataPlayer>;
using NativeIds = Il2CppSystem.Collections.Generic.List<string>;

namespace DualRoster.CoachStandIns;

internal sealed class CoachPlayersScope : IDisposable
{
    private const float CoachPlayerDefault = 7;
    private static readonly AttributeType[] PlayingAttributes =
    {
        AttributeType.Skill, AttributeType.Awp, AttributeType.Rifle, AttributeType.Pistol, AttributeType.Grenades,
        AttributeType.Creativity, AttributeType.Clutch, AttributeType.Tactic, AttributeType.Leader, AttributeType.Teamwork,
        AttributeType.Morale, AttributeType.Conflict, AttributeType.Productivity, AttributeType.StressResistance,
        AttributeType.Loyalty, AttributeType.Reaction, AttributeType.Eyesight, AttributeType.Immunity,
        AttributeType.Strength, AttributeType.Endurance
    };

    private readonly NativePlayers _players;
    private readonly List<string> _inserted = new();
    private DataTeam? _team;
    private NativeIds? _main;
    private NativeIds? _full;
    private bool _disposed;

    private CoachPlayersScope(NativePlayers players) => _players = players;

    internal static CoachPlayersScope? ForMatch(CoachMatchPlan plan, bool exposeSquad = true)
    {
        var scope = Create();
        if (scope == null) return null;
        try
        {
            scope.Insert(plan.Entry.Identity, plan.Team.Id, archived: false);
            if (exposeSquad) scope.UseLineup(plan);
            return scope;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    internal static CoachPlayersScope? ForArchive(IEnumerable<string> ids)
    {
        var identities = ids.Distinct(StringComparer.Ordinal).Select(CoachStandInService.ArchivedIdentity).OfType<CoachStandInIdentity>().ToArray();
        if (identities.Length == 0) return null;
        var scope = Create();
        if (scope == null) return null;
        try
        {
            foreach (var identity in identities) scope.Insert(identity, "", archived: true);
            return scope;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    internal static CoachPlayersScope? ForTournamentArchive(string tournamentId)
    {
        var entries = CoachStandInStore.Open()?.AppearancesAt(tournamentId);
        if (entries is not { Length: > 0 } || Create() is not { } scope) return null;
        try
        {
            foreach (var entry in entries) scope.Insert(entry.Identity, entry.TeamId, archived: true);
            return scope;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    private static CoachPlayersScope? Create() => DataPlayers.Dict?.TryCast<NativePlayers>() is { } players ? new(players) : null;

    private void Insert(CoachStandInIdentity identity, string team, bool archived)
    {
        if (_players.ContainsKey(identity.Id)) return;
        var player = new DataPlayer(autofill: false)
        {
            Id = identity.Id,
            TeamId = team,
            Nick = identity.Nick,
            Country = identity.Country,
            Name = identity.Name,
            Surname = identity.Surname,
            PhotoKey = identity.Photo,
            IsCustomPhoto = identity.CustomPhoto,
            BirthDate = new Il2CppSystem.DateTime(identity.BirthTicks),
            Retired = archived
        };
        player.PhysicalStatus = new PhysicalStatus(player);
        player.MentalStatus = new MentalStatus(MentalStatusType.Calm);
        player.Initialize();
        player.SetMainRole(PlayerMainRole.Rifler);
        player.SetSecondaryRole(PlayerSecondaryRole.None);
        player.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Other, 0);
        var former = string.IsNullOrEmpty(identity.FormerPlayerId) ? null : DataPlayers.Get(identity.FormerPlayerId);
        foreach (var attribute in PlayingAttributes)
        {
            var value = former?.Attributes?.GetValue(attribute) ?? CoachPlayerDefault;
            player.Attributes.SetValue(attribute, Math.Clamp(value * (former == null ? 1 : 0.72f), 4f, 12f), true, false);
        }
        _players.Add(identity.Id, player);
        _inserted.Add(identity.Id);
    }

    private void UseLineup(CoachMatchPlan plan)
    {
        _team = plan.Team;
        _main = _team.MainSquad;
        _full = _team.FullSquad;
        var main = new NativeIds();
        var full = new NativeIds();
        foreach (var id in plan.Entry.Core) main.Add(id == plan.Entry.InjuredId ? plan.Entry.Identity.Id : id);
        foreach (var id in _full) full.Add(id);
        if (!full.Contains(plan.Entry.Identity.Id)) full.Add(plan.Entry.Identity.Id);
        RosterRules.NativeMainSquad.SetWithoutNotification(_team, main);
        _team.FullSquad = full;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_team == null) return;
            RosterRules.NativeMainSquad.SetWithoutNotification(_team, _main);
            _team.FullSquad = _full;
        }
        finally
        {
            foreach (var id in _inserted) _players.Remove(id);
        }
    }
}
