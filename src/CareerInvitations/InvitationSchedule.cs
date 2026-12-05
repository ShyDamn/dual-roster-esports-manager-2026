namespace DualRoster.CareerInvitations;

internal readonly record struct InvitationWindow(DateTime Opens, DateTime Deadline);

internal static class InvitationSchedule
{
    // Cologne: https://pro.eslgaming.com/tour/zh/2026/03/key-information-for-iem-cologne-major-2026/
    // Singapore: https://news.pglesports.com/news/1775727332131-pgl-major-singapore-2026-introduces-3rd-place-decider-match-vrs-ranking-set-for-november-2
    // Editions without published dates use an in-game planning window.
    internal static InvitationWindow ForMajor(DateTime start, DateTime nativeRegistration)
    {
        var published = (start.Year, start.Month) switch
        {
            (2026, <= 7) => new InvitationWindow(new DateTime(2026, 4, 6), new DateTime(2026, 4, 13)),
            (2026, > 7) => new InvitationWindow(new DateTime(2026, 11, 2), new DateTime(2026, 11, 6)),
            _ => new InvitationWindow(start.Date.AddDays(-42), start.Date.AddDays(-35))
        };
        if (published.Deadline < nativeRegistration.Date && published.Opens >= start.Date.AddDays(-100)) return published;
        return new InvitationWindow(nativeRegistration.Date.AddDays(-14), nativeRegistration.Date.AddDays(-7));
    }

    internal static InvitationWindow ForDirectEvent(DateTime nativeRegistration) =>
        new(nativeRegistration.Date.AddDays(-21), nativeRegistration.Date.AddDays(-14));
}
