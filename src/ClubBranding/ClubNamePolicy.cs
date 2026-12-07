using System.Globalization;
using System.Text;

namespace DualRoster.ClubBranding;

internal enum ClubNameProblem { None, FullNameRequired, ShortNameRequired, InvalidText, FullNameTooLong, ShortNameTooLong }

internal readonly record struct ClubNameInput(string FullName, string ShortName, ClubNameProblem Problem);

internal static class ClubNamePolicy
{
    internal const int MaxFullNameLength = 128;
    internal const int MaxShortNameLength = 64;

    internal static ClubNameInput Normalize(string? fullName, string? shortName)
    {
        var full = fullName ?? "";
        var shortTitle = shortName ?? "";
        if (HasInvalidCharacters(full) || HasInvalidCharacters(shortTitle))
            return new(full, shortTitle, ClubNameProblem.InvalidText);
        try
        {
            full = full.Trim().Normalize(NormalizationForm.FormC);
            shortTitle = shortTitle.Trim().Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return new(full, shortTitle, ClubNameProblem.InvalidText);
        }

        var problem = full.Length == 0 ? ClubNameProblem.FullNameRequired :
            shortTitle.Length == 0 ? ClubNameProblem.ShortNameRequired :
            full.Length > MaxFullNameLength ? ClubNameProblem.FullNameTooLong :
            shortTitle.Length > MaxShortNameLength ? ClubNameProblem.ShortNameTooLong : ClubNameProblem.None;
        return new(full, shortTitle, problem);
    }

    internal static bool IsTitleTaken(string proposed, IEnumerable<string?> otherTitles) =>
        otherTitles.Any(title => string.Equals(proposed.Trim(), title?.Trim(), StringComparison.OrdinalIgnoreCase));

    private static bool HasInvalidCharacters(string value) => value.Any(character =>
        character is '<' or '>' || char.IsControl(character) ||
        char.GetUnicodeCategory(character) is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);
}
