using System.Globalization;

namespace DualRoster.CareerCalendarConflicts;

internal readonly record struct DeferredAttendance(int Activity, DateTime? StartsOn);

internal static class AttendanceLetterText
{
    private static readonly string[] RussianActivity = { "Фотосессия", "Социальные сети", "Трансляция", "Неделя PR" };
    private static readonly string[] EnglishActivity = { "Photo shoot", "Social media", "Stream", "PR week" };
    private const string RussianPlanned = " — назначено на ";
    private const string EnglishPlanned = " — scheduled for ";
    private const string RussianWaiting = " — ждёт свободного периода.";
    private const string EnglishWaiting = " — waiting for a clear window.";

    internal static string Pending(DeferredAttendance entry, bool russian)
    {
        var activity = ActivityName(entry.Activity, russian);
        return entry.StartsOn is { } date
            ? activity + (russian ? RussianPlanned : EnglishPlanned) + FormatDate(date)
            : activity + (russian ? RussianWaiting : EnglishWaiting);
    }

    internal static string Started(int activity, DateTime today, bool russian) =>
        ActivityName(activity, russian) + (russian ? " — начато " : " — started ") + FormatDate(today);

    internal static string Failed(int activity, bool russian) => ActivityName(activity, russian) + (russian
        ? " — игра не подтвердила запуск."
        : " — the game did not confirm the start.");

    internal static bool TryReadPending(string? text, bool russian, out DeferredAttendance entry)
    {
        entry = default;
        if (string.IsNullOrEmpty(text)) return false;
        var activityNames = russian ? RussianActivity : EnglishActivity;
        for (var index = 0; index < activityNames.Length; index++)
        {
            var name = activityNames[index];
            if (text == name + (russian ? RussianWaiting : EnglishWaiting))
            {
                entry = new DeferredAttendance(index, null);
                return true;
            }
            var prefix = name + (russian ? RussianPlanned : EnglishPlanned);
            if (text.StartsWith(prefix, StringComparison.Ordinal) &&
                DateTime.TryParseExact(text[prefix.Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date))
            {
                entry = new DeferredAttendance(index, date);
                return true;
            }
        }
        return false;
    }

    internal static string FormatDate(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string ActivityName(int activity, bool russian) => (russian ? RussianActivity : EnglishActivity)[activity];
}
