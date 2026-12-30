using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Database;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed record DatabaseRule(bool Unique, string?[] Parameters, DatabaseRuleSnapshot? Builder = null)
    {
        public static DatabaseRule FromBuilder(DatabaseRuleSnapshot definition) => new(definition.Unique, (string?[])definition.Parameters.Clone(), definition);
        public static DatabaseRule Parse(bool unique, string? arguments)
        {
            var parameters = arguments is null ? [] : ParseChoiceFields(arguments);
            if (parameters.Length == 0 || string.IsNullOrEmpty(parameters[0]))
                throw new ArgumentException($"Validation rule {(unique ? "unique" : "exists")} requires a table.");
            var extraStart = unique ? 4 : 2;
            if (parameters.Length > extraStart && (parameters.Length - extraStart) % 2 != 0)
                throw new ArgumentException("Database validation extra conditions require column/value pairs.");
            return new(unique, parameters);
        }

        public DatabaseRule Bind(Field source, string[] path)
        {
            if (!Unique || !source.Path.Any(segment => segment.Wildcard)) return this;
            var keys = source.Path.Select((segment, index) => segment.Wildcard ? path[index] : null).OfType<string>().ToArray();
            string? BindParameter(string? parameter, int parameterIndex)
            {
                if (parameter is null) return null;
                var reference = parameterIndex == 2 && parameter.Contains('[') && parameter.Contains(']');
                var index = 0;
                return Regex.Replace(parameter, @"\*", _ =>
                {
                    if (index >= keys.Length) throw new ArgumentException("Unique rule parameters contain more wildcards than the attribute.");
                    var key = keys[index++];
                    return reference ? key.Replace(".", @"\.").Replace("*", @"\*") : key;
                });
            }
            return this with { Parameters = Parameters.Select(BindParameter).ToArray() };
        }

        public bool Passes(string[] path, JsonElement value, ValidationRun run)
        {
            var array = value.ValueKind is JsonValueKind.Array or JsonValueKind.Object;
            var entries = array ? Entries(value).Select(pair => pair.Value).ToArray() : [];
            var expected = array ? entries.Select(ScalarText).Distinct(StringComparer.Ordinal).Count() : 1;
            if (!Unique && expected == 0) return true;
            var verifier = run.PresenceVerifier ??= run.ResolvePresence?.Invoke();
            if (verifier is null) throw new InvalidOperationException("Database validation requires an IPresenceVerifier.");
            var target = Parameters[0]!;
            var dot = target.IndexOf('.');
            var connection = Builder?.QualifiedTable is not null ? Builder.Connection : Builder?.Connection ?? (dot < 0 ? null : target[..dot]);
            var table = Builder?.QualifiedTable ?? (dot < 0 ? target : target[(dot + 1)..]);
            var wildcard = run.WildcardAttributes.Contains(JsonSerializer.Serialize(path));
            var column = Parameters.Length > 1 && Parameters[1] is { } supplied && supplied != "NULL" ? supplied :
                wildcard && !NumericString().IsMatch(path[^1]) ? path[^1] : string.Join('.', path);
            var extra = ExtraConditions();
            if (!Unique)
                return (array ? verifier.GetMultiCount(table, column, entries.Select(JsonData.ConvertJson), extra, connection) :
                    verifier.GetCount(table, column, JsonData.ConvertJson(value), extra: extra, connectionName: connection)) >= expected;

            object? ignore = null; string? idColumn = null;
            if (Parameters.Length > 2 && Parameters[2] is { } parameter)
            {
                idColumn = Parameters.Length > 3 ? Parameters[3] ?? "id" : "id";
                var match = Regex.Match(parameter, @"\[(.*)\]", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));
                var candidate = match.Success ? ReadPath(run.Root, ParsePath(match.Groups[1].Value).Select(segment => segment.Name).ToArray()) : default;
                var text = !match.Success ? parameter : candidate.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : ScalarText(candidate);
                if (text is not null && !text.Equals("null", StringComparison.OrdinalIgnoreCase))
                {
                    var trimmed = PhpNumber.TrimFilter(text);
                    if (PhpNumber.IsFilterInteger(trimmed)) text = long.Parse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                    ignore = StripSlashes(text);
                }
            }
            return verifier.GetCount(table, column, JsonData.ConvertJson(value), ignore, idColumn, extra, connection) == 0;
        }

        private Dictionary<string, object?> ExtraConditions()
        {
            if (Builder is not null) return new(Builder.Conditions, StringComparer.Ordinal);
            var extra = new Dictionary<string, object?>(StringComparer.Ordinal);
            for (var index = Unique ? 4 : 2; index + 1 < Parameters.Length; index += 2)
            {
                var column = Parameters[index] ?? ""; var value = Parameters[index + 1];
                if (extra.TryAdd(column, value)) continue;
                var key = 0;
                while (extra.ContainsKey(key.ToString(CultureInfo.InvariantCulture))) key++;
                extra[key.ToString(CultureInfo.InvariantCulture)] = (Action<SqliteQueryBuilder>)(query => SqlitePresenceVerifier.AddCondition(query, column, value));
            }
            return extra;
        }

        private static string StripSlashes(string value)
        {
            var result = new StringBuilder();
            for (var index = 0; index < value.Length; index++)
            {
                if (value[index] != '\\') { result.Append(value[index]); continue; }
                if (++index < value.Length) result.Append(value[index] == '0' ? '\0' : value[index]);
            }
            return result.ToString();
        }
    }
}
