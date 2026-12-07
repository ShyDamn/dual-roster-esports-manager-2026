using DualRoster.Shared;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace DualRoster.StaffDevelopment;

[HarmonyPatch(typeof(AttributeBreakdownTooltip), nameof(AttributeBreakdownTooltip.Build),
    typeof(DataUser), typeof(AttributeType), typeof(EmailsDatabase))]
internal static class StaffPotentialTooltip
{
    private static void Postfix(DataUser __0, AttributeType __1, ref string __result)
    {
        var staff = __0?.TryCast<DataStaff>();
        if (staff?.Attributes?.AttributesDictionary == null || !staff.Attributes.AttributesDictionary.ContainsKey(__1) ||
            !Rules.IsPlayerTeam(DataTeams.Get(staff.TeamId)) || !StaffCareerDevelopment.TechnicalSkills(staff.Role).Contains(__1)) return;
        var current = staff.Attributes.GetValue(__1);
        var potential = Math.Max(current, StaffCareerDevelopment.Potential(staff, __1));
        if (!float.IsFinite(potential)) return;

        var value = potential.ToString("0.0", UiText.Culture);
        __result += "\n" + UiText.T($"Потенциал навыка: {value}", $"Skill potential: {value}");
        if (staff.Attributes.GetHistory(__1) is not { Length: > 1 }) return;
        var monthly = staff.Attributes.GetDelta(__1);
        if (monthly <= 0f) return;
        var change = monthly.ToString("+0.00", UiText.Culture);
        __result += "\n" + UiText.T($"Рост за месяц: {change}", $"Monthly development: {change}");
    }
}

[HarmonyPatch(typeof(StaffAttributesDefenition), nameof(StaffAttributesDefenition.Fill),
    typeof(DataUser), typeof(Il2CppStructArray<AttributeType>), typeof(AttributeListVC))]
internal static class ManagerAttributeListPatch
{
    private static void Prefix(DataUser __0, ref Il2CppStructArray<AttributeType> __1)
    {
        var staff = __0?.TryCast<DataStaff>();
        if (staff?.Role != StaffRole.CEO || __1?.Pointer != UserAttributeGroups.CeoTechnical.Pointer ||
            staff.Attributes?.AttributesDictionary == null) return;
        __1 = StaffCareerDevelopment.TechnicalSkills(StaffRole.CEO)
            .Where(staff.Attributes.AttributesDictionary.ContainsKey).ToArray();
    }
}
