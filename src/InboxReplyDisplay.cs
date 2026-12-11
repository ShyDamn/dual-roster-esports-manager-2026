using DualRoster.CareerInvitations;
using DualRoster.Shared;
using HarmonyLib;

namespace DualRoster;

[HarmonyPatch(typeof(EmailView), nameof(EmailView.SetupBody), new[] { typeof(DataEmail) })]
internal static class InboxReplyDisplay
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(EmailView __instance, DataEmail __0)
    {
        if (__0 is not { IsIncoming: true } || __instance._bodyAfterContent is not { } body ||
            Invitations.Content(__0) is not { } invitation || EarlyInvites.LetterReply(invitation) is not { } reply) return;
        body.text = IdentityMessaging.IdentityMessageDisplay.RestoreVisibleNames(Append(__0.BodyAfterContent, reply));
        body.gameObject.SetActive(true);
    }

    internal static string Append(string? body, string reply) =>
        string.IsNullOrWhiteSpace(body) ? reply : body + "\n\n" + reply;
}

[HarmonyPatch(typeof(LawsuitEmailActions), nameof(LawsuitEmailActions.Confirm))]
internal static class CourtReplyReceipt
{
    private static void Prefix(LawsuitEmailActions __instance, out DataEmail? __state) =>
        __state = __instance.Content?.Email is { IsActive: true } email ? email : null;

    private static void Postfix(LawsuitEmailActions __instance, DataEmail? __state)
    {
        if (__state is not { IsActive: false } email || __instance.Content?.LawsuitData is not { } lawsuit) return;
        try
        {
            var pending = LawsuitEventEngine.Instance?.CaptureState()?.PendingVerdicts;
            var verdict = pending?.ToArray().FirstOrDefault(entry => entry?.Lawsuit?.Pointer == lawsuit.Pointer);
            if (verdict == null) return;
            var date = new DateTime(verdict.VerdictDate.Ticks).ToString("dd.MM.yyyy");
            var reply = UiText.T($"Дело передано в суд. Решение ожидается {date}.", $"Case sent to court. The verdict is expected on {date}.");
            email.BodyAfterContent = InboxReplyDisplay.Append(email.BodyAfterContent, reply);
        }
        catch (Exception error) { Plugin.Logger.LogWarning($"Could not show the court reply: {error.Message}"); }
    }
}
