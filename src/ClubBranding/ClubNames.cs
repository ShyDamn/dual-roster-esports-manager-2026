using DualRoster.Identity;
using DualRoster.IdentityMessaging;
using DualRoster.Shared;

namespace DualRoster.ClubBranding;

internal readonly record struct ClubNamePreview(string FullName, string ShortName);

internal readonly record struct ClubNameValidation(string FullName, string ShortName, string? Error)
{
    internal bool IsValid => Error == null;
}

internal static class ClubNames
{
    internal static ClubNamePreview Preview(DataTeam team) =>
        new(IdentityAliasRuntime.TeamDisplayName(team), IdentityAliasRuntime.TeamNick(team));

    internal static ClubNameValidation Validate(DataTeam team, string fullName, string shortName)
    {
        var input = ClubNamePolicy.Normalize(fullName, shortName);
        if (!CanRename(team) || CurrentPath() == null)
            return Invalid(input, UiText.T("Название можно изменить только у своего клуба в текущей карьере.",
                "You can only rename your own club in the current career."));
        if (input.Problem != ClubNameProblem.None) return Invalid(input, ValidationMessage(input.Problem));

        var current = Preview(team);
        if (input.FullName == current.FullName && input.ShortName == current.ShortName)
            return new(input.FullName, input.ShortName, null);

        var otherTitles = TitlesOfOtherClubs(team.Id).ToArray();
        if (input.FullName != current.FullName && ClubNamePolicy.IsTitleTaken(input.FullName, otherTitles) ||
            input.ShortName != current.ShortName && ClubNamePolicy.IsTitleTaken(input.ShortName, otherTitles))
            return Invalid(input, UiText.T("Такое название или сокращение уже использует другой клуб.",
                "Another club already uses this name or short name."));
        return new(input.FullName, input.ShortName, null);
    }

    internal static bool TryApply(DataTeam team, string fullName, string shortName, out string? error)
    {
        var validation = Validate(team, fullName, shortName);
        error = validation.Error;
        if (!validation.IsValid || CurrentPath() is not { } path) return false;

        var current = Preview(team);
        if (validation.FullName == current.FullName && validation.ShortName == current.ShortName) return true;

        var before = new ClubNamePreview(team.Name, team.Nick);
        var previousTitles = SavedIdentity(team)?.PreviousFullNames ?? Array.Empty<string>();
        var history = previousTitles.Append(before.FullName).Append(current.FullName)
            .Where(name => !string.IsNullOrWhiteSpace(name) && name != validation.FullName)
            .Distinct(StringComparer.Ordinal).ToArray();
        var requested = new ClubNameIdentity(validation.FullName, validation.ShortName, history);
        try
        {
            SetNativeNames(team, new(requested.FullName, requested.ShortName));
            if (ClubNameStore.Write(path, team.Id, requested))
            {
                IdentityMessageCatalog.Invalidate();
                return true;
            }
        }
        catch (Exception problem)
        {
            Plugin.Logger.LogWarning($"The club name could not be changed: {problem.Message}");
        }
        SetNativeNames(team, before);
        error = UiText.T("Не удалось сохранить название клуба.", "The club name could not be saved.");
        return false;
    }

    internal static ClubNameIdentity? SavedIdentity(DataTeam team) =>
        string.IsNullOrWhiteSpace(team.Id) ? null : ClubNameStore.Read(CurrentPath(), team.Id);

    internal static void RestoreActiveTeam()
    {
        if (GlobalValues.DataTeam is not { } team || !CanRename(team) || SavedIdentity(team) is not { } name) return;
        if (team.Name == name.FullName && team.Nick == name.ShortName) return;
        SetNativeNames(team, new(name.FullName, name.ShortName));
        IdentityMessageCatalog.Invalidate();
    }

    internal static void RestoreSave(string slot, SlotController.SlotData? data)
    {
        ClubNameStore.Invalidate();
        IdentityMessageCatalog.Invalidate();
        if (data?.Teams == null || data.GlobalValuesData?.TeamId is not { Length: > 0 } id ||
            ClubNameStore.Read(ClubNameStore.CareerPath(slot, data.WorldSeed), id) is not { } name) return;

        for (var index = 0; index < data.Teams.Count; index++)
        {
            var team = data.Teams[index];
            if (team is not { IsAcademy: false } || team.Id != id) continue;
            SetNativeNames(team, new(name.FullName, name.ShortName));
            return;
        }
    }

    private static bool CanRename(DataTeam? team) => team is { IsAcademy: false, IsDisbanded: false } &&
        GlobalValues.DataTeam is { } active && team.Pointer == active.Pointer && active.Id == team.Id;

    private static string? CurrentPath() => ClubNameStore.CareerPath(SlotController.CurrentSlot, GlobalValues.WorldSeed);

    private static void SetNativeNames(DataTeam team, ClubNamePreview names)
    {
        team.Name = names.FullName;
        team.Nick = names.ShortName;
    }

    private static IEnumerable<string?> TitlesOfOtherClubs(string owner)
    {
        var teams = DataTeams.List;
        if (teams == null) yield break;
        var count = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
        for (var i = 0; i < count; i++)
        {
            if (teams[i] is not { } team || team.Id == owner || team.IsDisbanded) continue;
            yield return team.Name;
            yield return team.Nick;
            yield return IdentityAliasRuntime.TeamDisplayName(team);
            yield return IdentityAliasRuntime.TeamNick(team);
        }
    }

    private static ClubNameValidation Invalid(ClubNameInput input, string error) => new(input.FullName, input.ShortName, error);

    private static string ValidationMessage(ClubNameProblem problem) => problem switch
    {
        ClubNameProblem.FullNameRequired => UiText.T("Укажи полное название.", "Enter the full name."),
        ClubNameProblem.ShortNameRequired => UiText.T("Укажи короткое название.", "Enter the short name."),
        ClubNameProblem.FullNameTooLong => UiText.T($"Полное название может содержать до {ClubNamePolicy.MaxFullNameLength} символов.",
            $"The full name can contain up to {ClubNamePolicy.MaxFullNameLength} characters."),
        ClubNameProblem.ShortNameTooLong => UiText.T($"Короткое название может содержать до {ClubNamePolicy.MaxShortNameLength} символов.",
            $"The short name can contain up to {ClubNamePolicy.MaxShortNameLength} characters."),
        _ => UiText.T("Удали разметку и переносы строк из названия.", "Remove markup and line breaks from the name.")
    };
}
