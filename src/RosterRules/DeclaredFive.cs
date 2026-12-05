namespace DualRoster.RosterRules;

internal sealed class DeclaredFive
{
    private readonly string[] _starters;
    private readonly string? _substitute;

    internal DeclaredFive(IEnumerable<string> starters, string? substitute)
    {
        _starters = starters.ToArray();
        if (_starters.Length != RosterRulePolicy.CoreSize || _starters.Any(string.IsNullOrWhiteSpace) ||
            _starters.Distinct(StringComparer.Ordinal).Count() != RosterRulePolicy.CoreSize)
            throw new ArgumentException("A declared lineup requires five distinct players.", nameof(starters));
        if (substitute != null && (string.IsNullOrWhiteSpace(substitute) || _starters.Contains(substitute, StringComparer.Ordinal)))
            throw new ArgumentException("The substitute must be distinct from the declared five.", nameof(substitute));
        _substitute = substitute;
    }

    internal string[] Field(IReadOnlyList<string> preferred, Func<string, bool> available)
    {
        if (preferred.Count == RosterRulePolicy.CoreSize &&
            preferred.Distinct(StringComparer.Ordinal).Count() == RosterRulePolicy.CoreSize &&
            preferred.All(id => (id == _substitute || _starters.Contains(id, StringComparer.Ordinal)) && available(id)))
            return preferred.ToArray();

        var eligible = _starters.Where(available).ToArray();
        if (eligible.Length != RosterRulePolicy.CoreSize - 1 || _substitute == null || !available(_substitute)) return eligible;

        var reserve = _substitute;
        return _starters.Select(id => eligible.Contains(id, StringComparer.Ordinal) ? id : reserve).ToArray();
    }
}
