using System.Text.Json;

namespace DualRoster;

internal static class EconomyActivation
{
    private sealed record ActivationRecord(long EffectiveFromTicks);
    private static readonly object Sync = new();
    private static string _slot = "";
    private static long _effectiveFromTicks;
    private static bool _canWrite;

    internal static void InitializeForCurrentCareer(Il2CppSystem.DateTime currentDate)
    {
        if (currentDate.Ticks <= 0) return;
        var slot = SlotController.CurrentSlot;
        if (!IsValidSlot(slot)) return;
        lock (Sync)
        {
            if (_slot == slot && _effectiveFromTicks > 0 && currentDate.Ticks >= _effectiveFromTicks) return;
            var sameSlotWithEarlierDate = _slot == slot && _effectiveFromTicks > 0 && currentDate.Ticks < _effectiveFromTicks;
            _slot = slot;
            _effectiveFromTicks = 0;
            _canWrite = false;
            var path = FilePath(slot);
            try
            {
                if (sameSlotWithEarlierDate)
                {
                    _effectiveFromTicks = currentDate.Ticks;
                    Save(path, new ActivationRecord(_effectiveFromTicks));
                }
                else if (File.Exists(path))
                {
                    if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Activation record is too large.");
                    var saved = JsonSerializer.Deserialize<ActivationRecord>(File.ReadAllText(path))
                        ?? throw new InvalidDataException("Activation record is empty.");
                    if (saved.EffectiveFromTicks <= 0) throw new InvalidDataException("Activation date is invalid.");
                    _effectiveFromTicks = currentDate.Ticks < saved.EffectiveFromTicks ? currentDate.Ticks : saved.EffectiveFromTicks;
                }
                else
                {
                    _effectiveFromTicks = currentDate.Ticks;
                    Save(path, new ActivationRecord(_effectiveFromTicks));
                }
                _canWrite = true;
            }
            catch (Exception e)
            {
                // Fail closed: malformed attribution state must not reprice old events.
                _effectiveFromTicks = 0;
                _canWrite = false;
                Plugin.Logger.LogWarning($"Major royalty activation date unavailable for slot {slot}; historical payouts stay native: {e.Message}");
            }
        }
    }

    internal static bool IsForwardEvent(Il2CppSystem.DateTime eventStart)
    {
        var slot = SlotController.CurrentSlot;
        bool initialize;
        lock (Sync) initialize = _slot != slot || _effectiveFromTicks <= 0;
        // A finance screen may open before the first calendar event runs after
        // loading a save. Load its durable marker on demand in that case.
        if (initialize) InitializeForCurrentCareer(GlobalValues.CurrentDate);
        lock (Sync) return _canWrite && _effectiveFromTicks > 0 && eventStart.Ticks > _effectiveFromTicks;
    }

    private static bool IsValidSlot(string? slot) => !string.IsNullOrEmpty(slot) && slot.Length <= 64
        && slot.All(c => char.IsLetterOrDigit(c) || c is '-' or '_');

    private static string FilePath(string slot) => Path.Combine(MessagePackStorage.PATH, "DualRoster", $"economy-activation-{slot}.json");

    private static void Save(string path, ActivationRecord record)
    {
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(record));
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
