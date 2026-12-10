using System.Globalization;
using HarmonyLib;

namespace DualRoster.CareerPeople;

internal sealed class EmergingTalentGeneration
{
    private readonly int _day;
    private readonly string _path;
    private readonly HashSet<string> _existingIds;

    private EmergingTalentGeneration(int day, string path, HashSet<string> existingIds)
    {
        _day = day;
        _path = path;
        _existingIds = existingIds;
    }

    internal static EmergingTalentGeneration? Start()
    {
        if (RetirementRoll.BirthsOwed <= 0 || string.IsNullOrEmpty(SlotController.CurrentSlot) || GlobalValues.DataTeam == null)
            return null;
        var slot = SlotController.CurrentSlot;
        if (slot.Any(character => character is < '0' or > '9')) return null;

        var path = Path.Combine(MessagePackStorage.PATH, slot, "DualRoster", $"emerging-talent-{GlobalValues.WorldSeed}.txt");
        var day = DateOnly.FromDateTime(new DateTime(GlobalValues.CurrentDate.Ticks)).DayNumber;
        int? previousDay = null;
        if (File.Exists(path))
        {
            if (new FileInfo(path).Length > 16 ||
                !int.TryParse(File.ReadAllText(path), NumberStyles.None, CultureInfo.InvariantCulture, out var previous) ||
                previous is <= 0 || previous > DateOnly.MaxValue.DayNumber) return null;
            previousDay = previous;
        }

        if (!EmergingTalentPolicy.CanPrepareOn(day, previousDay)) return null;
        // Snapshot the native replacement batch. Detouring GeneratePlayer's nullable native
        // parameter would interrupt the generator before it can register the new player.
        var existingIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var player in RegisteredPlayers()) existingIds.Add(player.Id);
        return new EmergingTalentGeneration(day, path, existingIds);
    }

    internal void Complete()
    {
        DataPlayer? prospect = null;
        foreach (var player in RegisteredPlayers())
        {
            if (_existingIds.Contains(player.Id) || !Eligible(player)) continue;
            if (prospect == null || player.Potential > prospect.Potential ||
                player.Potential == prospect.Potential && string.CompareOrdinal(player.Id, prospect.Id) < 0)
                prospect = player;
        }
        if (prospect == null || DataPlayers.Get(prospect.Id)?.Pointer != prospect.Pointer) return;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        try
        {
            File.WriteAllText(temporary, _day.ToString(CultureInfo.InvariantCulture));
            File.Move(temporary, _path, true);
            ApplyProfile(prospect);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static IEnumerable<DataPlayer> RegisteredPlayers()
    {
        var players = DataPlayers.List;
        if (players == null) yield break;
        var count = players.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        for (var index = 0; index < count; index++)
        {
            var player = players[index];
            if (player != null && !string.IsNullOrEmpty(player.Id)) yield return player;
        }
    }

    private static void ApplyProfile(DataPlayer player)
    {
        var before = player.Rating;
        var profile = EmergingTalentPolicy.Profile(GlobalValues.WorldSeed, player.Id);
        var isSniper = player.MainRole == PlayerMainRole.AWPer;
        Raise(player.Attributes, AttributeType.Skill, profile.Skill);
        Raise(player.Attributes, isSniper ? AttributeType.Awp : AttributeType.Rifle, profile.MainWeapon);
        Raise(player.Attributes, isSniper ? AttributeType.Rifle : AttributeType.Awp, profile.OtherWeapon);
        Raise(player.Attributes, AttributeType.Pistol, profile.Pistol);
        Raise(player.Attributes, AttributeType.Reaction, profile.Reaction);
        Raise(player.Attributes, AttributeType.Creativity, profile.Creativity);
        Raise(player.Attributes, AttributeType.Clutch, profile.Clutch);
        Raise(player.Attributes, AttributeType.Tactic, profile.Tactics);
        Raise(player.Attributes, AttributeType.Grenades, profile.Grenades);
        Raise(player.Attributes, AttributeType.StressResistance, profile.StressResistance);
        Raise(player.Attributes, AttributeType.Eyesight, isSniper ? profile.Eyesight : profile.Eyesight - .12f);
        Raise(player.Attributes, AttributeType.Teamwork, isSniper ? profile.Teamwork - .12f : profile.Teamwork);
        if (player.Potential < profile.Potential) player.SetAuthoredPotentialForCurrentAge(profile.Potential);
        var date = new DateTime(GlobalValues.CurrentDate.Ticks);
        Plugin.Logger.LogInfo(FormattableString.Invariant(
            $"Early prospect generated: {player.Nick}, age {player.Age}, rating {before:F2} -> {player.Rating:F2}, skill {player.Attributes.GetValue(AttributeType.Skill):F2}, potential {player.Potential:F3}. Player ID {player.Id}, date {date:yyyy-MM-dd}."));
    }

    private static bool Eligible(DataPlayer? player) => player is { Retired: false, Attributes: not null } &&
        string.IsNullOrEmpty(player.TeamId) && EmergingTalentPolicy.IsCandidate(player.Age, player.Potential);

    internal static void Raise(Attributes attributes, AttributeType type, float floor)
    {
        if (attributes.AttributesDictionary?.ContainsKey(type) != true) return;
        var before = attributes.GetValue(type);
        var after = EmergingTalentPolicy.ApplyFloor(before, floor, Attributes.MinValue, Attributes.MaxValue);
        if (after > before) attributes.SetValue(type, after, false, false);
    }
}

[HarmonyPatch(typeof(PlayerGeneration), nameof(PlayerGeneration.ChecForCreateEvent))]
internal static class EmergingTalentReplacementPatch
{
    private static void Prefix(out EmergingTalentGeneration? __state)
    {
        try { __state = EmergingTalentGeneration.Start(); }
        catch (Exception ex)
        {
            __state = null;
            Plugin.Logger.LogWarning($"Early prospect cadence was unavailable: {ex.Message}");
        }
    }

    private static Exception? Finalizer(Exception? __exception, EmergingTalentGeneration? __state)
    {
        if (__exception != null || __state == null) return __exception;
        try { __state.Complete(); }
        catch (Exception ex) { Plugin.Logger.LogWarning($"Early prospect preparation did not complete: {ex.Message}"); }
        return null;
    }
}
