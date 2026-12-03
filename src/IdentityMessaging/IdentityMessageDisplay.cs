using TMPro;

namespace DualRoster.IdentityMessaging;

/// <summary>Applies identity aliases to the current email view without writing serialized email fields.</summary>
internal static class IdentityMessageDisplay
{
    internal static string RestoreVisibleNames(string? text) => IdentityMessageCatalog.Current.Rewrite(text);

    internal static bool ContainsVisibleName(string? text, string? name) => IdentityMessageCatalog.Current.ContainsVisible(text, name);

    internal static void ApplyEmailHeader(EmailView view)
    {
        var rewriter = IdentityMessageCatalog.Current;
        Rewrite(view._authorName, rewriter);
        Rewrite(view._subject, rewriter);
    }

    internal static void ApplyEmailBody(EmailView view)
    {
        var rewriter = IdentityMessageCatalog.Current;
        Rewrite(view._greeting, rewriter);
        Rewrite(view._bodyBeforeContent, rewriter);
        Rewrite(view._bodyAfterContent, rewriter);
        Rewrite(view._closing, rewriter);
        if (view._contentBlock != null)
            foreach (var label in view._contentBlock.GetComponentsInChildren<TMP_Text>(true)) Rewrite(label, rewriter);
    }

    internal static void ApplyEmailRow(EmailRow row)
    {
        var rewriter = IdentityMessageCatalog.Current;
        Rewrite(row._author, rewriter);
        Rewrite(row._subject, rewriter);
        Rewrite(row._body, rewriter);
    }

    private static void Rewrite(TMP_Text? label, IdentityNameRewriter rewriter)
    {
        if (label == null) return;
        var current = label.text;
        var replacement = rewriter.Rewrite(current);
        if (!string.Equals(current, replacement, StringComparison.Ordinal)) label.text = replacement;
    }
}
