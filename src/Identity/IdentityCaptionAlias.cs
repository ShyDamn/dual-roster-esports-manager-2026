namespace DualRoster.Identity;

/// <summary>Rewrites only a caption whose complete value or delimited suffix is the native nickname.</summary>
internal static class IdentityCaptionAlias
{
    private static readonly char[] Separators = { '|', '·', ':', '—', '–' };

    internal static string ReplaceNick(string? caption, string? nativeNick, string? aliasNick)
    {
        if (string.IsNullOrEmpty(caption) || string.IsNullOrWhiteSpace(nativeNick) || string.IsNullOrWhiteSpace(aliasNick) ||
            !TryGetNickBounds(caption, nativeNick, out var start, out var end))
            return caption ?? string.Empty;

        return caption[..start] + aliasNick + caption[end..];
    }

    internal static bool HasNickSuffix(string? caption, string? nickname) =>
        !string.IsNullOrWhiteSpace(caption) && !string.IsNullOrWhiteSpace(nickname) && TryGetNickBounds(caption, nickname, out _, out _);

    internal static string ReplaceFullCaption(string? caption, string? firstName, string nativeNick, string? surname,
        string fullName, string nick)
    {
        if (string.IsNullOrWhiteSpace(caption) || string.IsNullOrWhiteSpace(fullName) ||
            string.IsNullOrWhiteSpace(nick) || string.IsNullOrWhiteSpace(nativeNick)) return caption ?? string.Empty;
        if (string.Equals(nick, nativeNick, StringComparison.Ordinal) &&
            string.Equals(fullName, $"{firstName} {surname}".Trim(), StringComparison.Ordinal)) return caption;
        var native = $"{firstName} \"{nativeNick}\" {surname}".Trim();
        return string.Equals(caption.Trim(), native, StringComparison.Ordinal) ? $"{fullName} ({nick})" : caption;
    }

    private static bool TryGetNickBounds(string caption, string nickname, out int start, out int end)
    {
        start = 0;
        end = caption.Length;
        while (start < end && char.IsWhiteSpace(caption[start])) start++;
        while (end > start && char.IsWhiteSpace(caption[end - 1])) end--;
        if (string.Equals(caption[start..end], nickname, StringComparison.Ordinal)) return true;

        for (var index = end - 1; index >= start; index--)
        {
            if (!Separators.Contains(caption[index])) continue;
            var suffixStart = index + 1;
            while (suffixStart < end && char.IsWhiteSpace(caption[suffixStart])) suffixStart++;
            if (!string.Equals(caption[suffixStart..end], nickname, StringComparison.Ordinal)) continue;
            start = suffixStart;
            return true;
        }

        start = 0;
        end = caption.Length;
        return false;
    }
}
