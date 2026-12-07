using System.Text;

namespace DualRoster.IdentityMessaging;

internal readonly record struct IdentityTextAlias(string NativeText, string DisplayText, bool IsCustom = false);

/// <summary>Rewrites verified identity names in visible text while leaving markup and placeholders intact.</summary>
internal sealed class IdentityNameRewriter
{
    private readonly Node _root = new();

    private IdentityNameRewriter(IEnumerable<IdentityTextAlias> aliases)
    {
        foreach (var alias in UniqueAliases(aliases)) Add(alias.NativeText, alias.DisplayText);
    }

    internal static IdentityNameRewriter Create(IEnumerable<IdentityTextAlias> aliases) => new(aliases);

    internal string Rewrite(string? value)
    {
        if (string.IsNullOrEmpty(value)) return value ?? string.Empty;
        StringBuilder? output = null;
        for (var index = 0; index < value.Length;)
        {
            if (value[index] == '<' && CopyMarkup(value, ref index, ref output)) continue;
            if ((value[index] == '[' || value[index] == '{') && CopyPlaceholder(value, ref index, ref output)) continue;
            if (TryGetProtectedTokenEnd(value, index, out var protectedEnd))
            {
                EnsureOutput(value, index, ref output).Append(value, index, protectedEnd - index);
                index = protectedEnd;
                continue;
            }
            if (TryMatch(value, index, out var matchEnd, out var replacement))
            {
                EnsureOutput(value, index, ref output).Append(replacement);
                index = matchEnd;
                continue;
            }
            output?.Append(value[index]);
            index++;
        }
        return output?.ToString() ?? value;
    }

    internal bool ContainsVisible(string? value, string? name)
    {
        if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(name)) return false;
        var visible = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length;)
        {
            if (SkipMarkup(value, ref index) || SkipPlaceholder(value, ref index)) continue;
            if (TryGetProtectedTokenEnd(value, index, out var protectedEnd))
            {
                index = protectedEnd;
                continue;
            }
            visible.Append(value[index++]);
        }
        return ContainsWholeName(visible.ToString(), name);
    }

    private static IEnumerable<IdentityTextAlias> UniqueAliases(IEnumerable<IdentityTextAlias> aliases)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var ambiguous = new HashSet<string>(StringComparer.Ordinal);
        var reserved = new HashSet<string>(StringComparer.Ordinal);
        foreach (var alias in aliases)
        {
            if (string.IsNullOrWhiteSpace(alias.NativeText) || string.IsNullOrWhiteSpace(alias.DisplayText)) continue;
            if (alias.IsCustom)
            {
                reserved.Add(alias.NativeText);
                continue;
            }
            if (ambiguous.Contains(alias.NativeText)) continue;
            if (names.TryGetValue(alias.NativeText, out var existing) && !string.Equals(existing, alias.DisplayText, StringComparison.Ordinal))
            {
                names.Remove(alias.NativeText);
                ambiguous.Add(alias.NativeText);
                continue;
            }
            names[alias.NativeText] = alias.DisplayText;
        }
        // A literal match also protects longer custom names containing a shorter alias.
        foreach (var name in reserved) names[name] = name;
        return names.Select(entry => new IdentityTextAlias(entry.Key, entry.Value));
    }

    private void Add(string nativeText, string displayText)
    {
        var node = _root;
        foreach (var character in nativeText)
        {
            if (!node.Children.TryGetValue(character, out var child))
                node.Children[character] = child = new Node();
            node = child;
        }
        node.Replacement = displayText;
    }

    private bool TryMatch(string value, int start, out int end, out string replacement)
    {
        end = start;
        replacement = string.Empty;
        if (start > 0 && IsWord(value[start - 1])) return false;
        var node = _root;
        string? best = null;
        var bestEnd = start;
        for (var index = start; index < value.Length; index++)
        {
            if (!node.Children.TryGetValue(value[index], out var child)) break;
            node = child;
            var next = index + 1;
            if (node.Replacement is not null && (next == value.Length || !IsWord(value[next])))
            {
                best = node.Replacement;
                bestEnd = next;
            }
        }
        if (best is null) return false;
        end = bestEnd;
        replacement = best;
        return true;
    }

    private static bool CopyMarkup(string value, ref int index, ref StringBuilder? output)
    {
        var end = value.IndexOf('>', index + 1);
        if (end < 0) return false;
        EnsureOutput(value, index, ref output).Append(value, index, end - index + 1);
        index = end + 1;
        return true;
    }

    private static bool SkipMarkup(string value, ref int index)
    {
        if (value[index] != '<') return false;
        var end = value.IndexOf('>', index + 1);
        if (end < 0) return false;
        index = end + 1;
        return true;
    }

    private static bool CopyPlaceholder(string value, ref int index, ref StringBuilder? output)
    {
        if (!TryGetPlaceholderEnd(value, index, out var end)) return false;
        EnsureOutput(value, index, ref output).Append(value, index, end - index);
        index = end;
        return true;
    }

    private static bool SkipPlaceholder(string value, ref int index)
    {
        if (!TryGetPlaceholderEnd(value, index, out var end)) return false;
        index = end;
        return true;
    }

    private static bool TryGetPlaceholderEnd(string value, int index, out int end)
    {
        end = index;
        if (value[index] != '[' && value[index] != '{') return false;
        var closing = value[index] == '[' ? ']' : '}';
        var closingIndex = value.IndexOf(closing, index + 1);
        if (closingIndex < 0 || closingIndex - index > 128) return false;
        end = closingIndex + 1;
        return true;
    }

    private static bool TryGetProtectedTokenEnd(string value, int index, out int end)
    {
        end = index;
        if (index > 0 && !char.IsWhiteSpace(value[index - 1]) && value[index - 1] != '<' && value[index - 1] != '>') return false;
        var tokenEnd = index;
        while (tokenEnd < value.Length && !char.IsWhiteSpace(value[tokenEnd]) && value[tokenEnd] != '<' && value[tokenEnd] != '>') tokenEnd++;
        if (tokenEnd == index) return false;
        var token = value.AsSpan(index, tokenEnd - index);
        if (token.IndexOf('@') < 0 && token.IndexOf("://", StringComparison.Ordinal) < 0 &&
            !token.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && !token.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) return false;
        end = tokenEnd;
        return true;
    }

    private static StringBuilder EnsureOutput(string value, int prefixLength, ref StringBuilder? output)
    {
        if (output is not null) return output;
        output = new StringBuilder(value.Length + 16);
        output.Append(value, 0, prefixLength);
        return output;
    }

    private static bool ContainsWholeName(string text, string name)
    {
        var offset = 0;
        while ((offset = text.IndexOf(name, offset, StringComparison.Ordinal)) >= 0)
        {
            var end = offset + name.Length;
            if ((offset == 0 || !IsWord(text[offset - 1])) && (end == text.Length || !IsWord(text[end]))) return true;
            offset = end;
        }
        return false;
    }

    private static bool IsWord(char value) => char.IsLetterOrDigit(value) || value == '_';

    private sealed class Node
    {
        internal readonly Dictionary<char, Node> Children = new();
        internal string? Replacement;
    }
}
