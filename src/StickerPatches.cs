using HarmonyLib;
using DualRoster.Identity;
using DualRoster.Shared;

namespace DualRoster;

internal static class StickerLabels
{
    private const string LegacyMarker = "\n\n[Dual Roster] ";
    private const string RussianMarker = "\n\nВыплата за наклейки · ";
    private const string EnglishMarker = "\n\nSticker payout · ";

    internal static void Apply(DataEmail? email)
    {
        var payout = email?.Content?.TryCast<StickerMoneyContent>()?.Payout;
        if (payout == null || email == null) return;
        var team = DataTeams.Get(payout.TeamId);
        if (!Rules.IsPlayerTeam(team)) return;
        var name = IdentityAliasRuntime.TeamDisplayName(team);
        if (name.Length == 0) return;
        var suffix = $" · {name}";
        var subject = email.Subject ?? "";
        if (!subject.EndsWith(suffix, StringComparison.Ordinal))
        {
            var legacySuffix = $" · {team.Name}";
            if (subject.EndsWith(legacySuffix, StringComparison.Ordinal)) subject = subject[..^legacySuffix.Length];
            email.Subject = subject + suffix;
        }
        var body = email.BodyAfterContent ?? "";
        var markerStart = new[] { LegacyMarker, RussianMarker, EnglishMarker }
            .Select(marker => body.LastIndexOf(marker, StringComparison.Ordinal)).Max();
        if (markerStart >= 0) body = body[..markerStart];
        email.BodyAfterContent = body + UiText.T(RussianMarker, EnglishMarker) + name + "\n" + UiText.T(
            $"Бюджет: {(team.IsAcademy ? "академия" : "основа")}. Начислено за всё время: {UiText.Money(payout.Earned)}. Осталось к продаже: {UiText.Money(payout.Remaining)}.",
            $"Budget: {(team.IsAcademy ? "academy" : "main team")}. Earned so far: {UiText.Money(payout.Earned)}. Remaining sales: {UiText.Money(payout.Remaining)}.");
    }
}

[HarmonyPatch(typeof(DataEmails), nameof(DataEmails.Add))]
internal static class StickerNewLetterPatch
{
    static void Prefix(DataEmail __0) => StickerLabels.Apply(__0);
}

[HarmonyPatch(typeof(EmailView), nameof(EmailView.SetupHeader))]
internal static class StickerOldLetterPatch
{
    static void Prefix(DataEmail __0) => StickerLabels.Apply(__0);
}

