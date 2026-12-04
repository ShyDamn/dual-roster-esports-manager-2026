using System.Globalization;
using System.Text;
using System.Text.Json;

namespace DualRoster;

internal sealed class WorkshopRosterDelta
{
    private readonly AcademyChange[] _changes;

    private WorkshopRosterDelta(AcademyChange[] changes) => _changes = changes;

    internal static WorkshopRosterDelta Load()
    {
        using var resource = typeof(WorkshopRosterDelta).Assembly.GetManifestResourceStream("DualRoster.WorldUpdatedRosterDelta.json")
            ?? throw new InvalidDataException("World Updated roster delta is missing.");
        var document = JsonSerializer.Deserialize<DeltaDocument>(resource, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        if (document is not { SchemaVersion: 1, SourceWorkshopItemId: "3789978860", Changes.Length: > 0 })
            throw new InvalidDataException("World Updated roster delta has an invalid format.");
        return new WorkshopRosterDelta(document.Changes);
    }

    internal string Apply(string teams, string players, out IReadOnlyList<string> applied)
    {
        applied = Array.Empty<string>();
        if (!Table.TryRead(teams, out var clubs, "Nick", "Academy") ||
            !Table.TryRead(players, out var roster, "Id", "Nick", "Name", "Surname", "Team", "Retired"))
            return players;

        var changed = new List<string>();
        foreach (var academy in _changes)
        {
            if (!clubs.HasUnique("Nick", academy.AcademyId) ||
                !clubs.HasUnique("Nick", academy.ParentId, "Academy", academy.AcademyId) ||
                !ApplyAcademy(roster, academy)) continue;
            changed.Add(academy.AcademyId);
        }
        applied = changed;
        return changed.Count == 0 ? players : roster.Write();
    }

    private static bool ApplyAcademy(Table roster, AcademyChange academy)
    {
        var members = roster.Members(academy.AcademyId);
        if (!members.Select(row => roster.Value(row, "Id")).SequenceEqual(academy.ExpectedCurrentMemberIds))
            return false;

        var edits = new List<(Row? Original, Row Revised)>();
        foreach (var change in academy.PlayerChanges)
        {
            if (!TryPrepareEdit(roster, change, out var original, out var revised)) return false;
            edits.Add((original, revised));
        }
        var prospectiveMembers = members.Where(row => edits.All(edit => edit.Original != row))
            .Concat(edits.Select(edit => edit.Revised).Where(row => roster.Value(row, "Team") == academy.AcademyId));
        var starters = prospectiveMembers.Select(row => roster.Value(row, "Id")).ToArray();
        if (starters.Length != 5 || !starters.ToHashSet(StringComparer.Ordinal).SetEquals(academy.StarterIds))
            return false;

        var byId = prospectiveMembers.ToDictionary(row => roster.Value(row, "Id"), StringComparer.Ordinal);
        roster.ReplaceAcademy(members, edits.Select(edit => edit.Original).OfType<Row>(), academy.StarterIds.Select(id => byId[id]));
        return true;
    }

    private static bool TryPrepareEdit(Table roster, PlayerChange change, out Row? original, out Row revised)
    {
        original = null;
        revised = null!;
        var matchingId = roster.Rows.Where(row => string.Equals(roster.Value(row, "Id"), change.Id,
            StringComparison.OrdinalIgnoreCase)).ToArray();
        if (change.Operation == "update")
        {
            if (matchingId.Length != 1 || roster.Value(matchingId[0], "Id") != change.Id ||
                change.Expect == null || !roster.Matches(matchingId[0], change.Expect)) return false;
            original = matchingId[0];
        }
        else if (change.Operation != "insert" || matchingId.Length != 0 || change.AliasesToRejectIfPresent == null ||
                 roster.ContainsAlias(change.AliasesToRejectIfPresent)) return false;

        var fields = new Dictionary<string, string>(change.Set, StringComparer.Ordinal) { ["Id"] = change.Id };
        if (change.GameRatings != null)
            foreach (var rating in change.GameRatings)
                fields.Add(rating.Key, rating.Value.ToString(CultureInfo.InvariantCulture));
        return roster.TryRevise(original, fields, out revised);
    }

    private sealed record DeltaDocument(int SchemaVersion, string SourceWorkshopItemId, AcademyChange[] Changes);
    private sealed record AcademyChange(string ParentId, string AcademyId, string[] ExpectedCurrentMemberIds,
        string[] StarterIds, PlayerChange[] PlayerChanges);
    private sealed record PlayerChange(string Operation, string Id, string[]? AliasesToRejectIfPresent,
        Dictionary<string, string>? Expect, Dictionary<string, string> Set, Dictionary<string, int>? GameRatings);

    private sealed record Row(string Raw, string[] Fields);

    private sealed class Table
    {
        private readonly Row _header;
        private readonly List<Row> _rows;
        private readonly Dictionary<string, int> _columns;
        private readonly string _newline;

        private Table(Row header, List<Row> rows, Dictionary<string, int> columns)
        {
            _header = header;
            _rows = rows;
            _columns = columns;
            _newline = header.Raw.EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        }

        internal IEnumerable<Row> Rows => _rows;
        internal string Value(Row row, string name) => row.Fields[_columns[name]];
        internal bool Matches(Row row, Dictionary<string, string> fields) => fields.All(field =>
            _columns.TryGetValue(field.Key, out var index) && row.Fields[index] == field.Value);

        internal bool HasUnique(string key, string id, string? field = null, string? value = null)
        {
            var rows = _rows.Where(row => Value(row, key) == id).Take(2).ToArray();
            return rows.Length == 1 && (field == null || Value(rows[0], field) == value);
        }

        internal Row[] Members(string team) => _rows.Where(row => Value(row, "Team") == team &&
            !string.Equals(Value(row, "Retired"), "true", StringComparison.OrdinalIgnoreCase) && Value(row, "Retired") != "1").ToArray();

        internal bool ContainsAlias(string[] aliases)
        {
            var identities = aliases.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return _rows.Any(row => identities.Contains(Value(row, "Id")) || identities.Contains(Value(row, "Nick")) ||
                identities.Contains($"{Value(row, "Name")} {Value(row, "Surname")}".Trim()));
        }

        internal bool TryRevise(Row? original, Dictionary<string, string> changes, out Row revised)
        {
            revised = null!;
            if (!changes.Keys.All(_columns.ContainsKey)) return false;
            var fields = original?.Fields.ToArray() ?? new string[_columns.Count];
            foreach (var (key, value) in changes) fields[_columns[key]] = value;
            var fieldsWithEmpty = fields.Select(value => value ?? string.Empty).ToArray();
            revised = new Row(string.Join(";", fieldsWithEmpty.Select(Escape)) + _newline, fieldsWithEmpty);
            return true;
        }

        internal void ReplaceAcademy(Row[] members, IEnumerable<Row> edited, IEnumerable<Row> starters)
        {
            var insertion = _rows.IndexOf(members[0]);
            var replaced = members.Concat(edited).ToHashSet();
            insertion -= _rows.Take(insertion).Count(replaced.Contains);
            _rows.RemoveAll(replaced.Contains);
            _rows.InsertRange(insertion, starters);
        }

        internal string Write()
        {
            var output = new StringBuilder(_header.Raw);
            foreach (var row in _rows)
            {
                if (output[^1] is not ('\r' or '\n')) output.Append(_newline);
                output.Append(row.Raw);
            }
            return output.ToString();
        }

        private static string Escape(string field) => field.IndexOfAny(new[] { ';', '\r', '\n', '"' }) < 0
            ? field : "\"" + field.Replace("\"", "\"\"") + "\"";

        internal static bool TryRead(string content, out Table table, params string[] requiredColumns)
        {
            table = null!;
            if (content.Length == 0 || content.Length > 32 * 1024 * 1024) return false;
            if (!TryReadRows(content, out var records) || records.Count < 2) return false;
            var header = records[0];
            var columns = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < header.Fields.Length; i++)
                if (!columns.TryAdd(header.Fields[i].TrimStart('\uFEFF'), i)) return false;
            records.RemoveAt(0);
            if (!requiredColumns.All(columns.ContainsKey) || records.Any(row => row.Fields.Length != columns.Count)) return false;
            table = new Table(header, records, columns);
            return true;
        }

        private static bool TryReadRows(string content, out List<Row> rows)
        {
            rows = new List<Row>();
            var offset = 0;
            while (offset < content.Length)
            {
                var start = offset;
                var fields = new List<string>();
                do
                {
                    if (!TryReadField(content, ref offset, out var field)) return false;
                    fields.Add(field);
                    if (offset == content.Length || content[offset] != ';') break;
                    offset++;
                } while (true);
                if (offset < content.Length && content[offset] == '\r') offset++;
                if (offset < content.Length && content[offset] == '\n') offset++;
                rows.Add(new Row(content[start..offset], fields.ToArray()));
            }
            return true;
        }

        private static bool TryReadField(string content, ref int offset, out string field)
        {
            var start = offset;
            if (offset == content.Length || content[offset] != '"')
            {
                while (offset < content.Length && !IsSeparator(content[offset])) offset++;
                field = content[start..offset];
                return true;
            }

            while (++offset < content.Length)
            {
                if (content[offset] != '"') continue;
                var end = offset++;
                if (offset < content.Length && content[offset] == '"') continue;
                field = content[(start + 1)..end].Replace("\"\"", "\"");
                return offset == content.Length || IsSeparator(content[offset]);
            }
            field = string.Empty;
            return false;
        }

        private static bool IsSeparator(char value) => value is ';' or '\r' or '\n';
    }
}
