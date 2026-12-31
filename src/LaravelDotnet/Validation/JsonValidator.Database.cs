using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Database;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private static readonly string DatabaseColumnPlaceholder = Guid.NewGuid().ToString("N");

    internal static INativeDatabaseRule CompileNativeDatabase(bool unique, string? arguments) =>
        new DatabaseRule(unique, arguments is null ? [] : ParseChoiceFields(arguments));
    internal static INativeDatabaseRule CompileNativeDatabase(DatabaseRuleSnapshot snapshot) => DatabaseRule.FromBuilder(snapshot);

    private static string NativeDatabaseText(object? value, Func<object, string>? stringValue)
    {
        value = FilePolicy.NativePlain(value);
        if (value is null) return "";
        if (Arr.Accessible(value)) return "Array";
        if (value is double number) return PhpNumber.FloatText(number);
        if (value is float single) return PhpNumber.FloatText(single);
        if (value is decimal precise) return PhpNumber.FloatText((double)precise);
        if (value is Microsoft.AspNetCore.Http.IFormFile && stringValue is not null) return stringValue(value);
        if (value is Microsoft.AspNetCore.Http.IFormFile)
            throw new InvalidOperationException("Database array comparison cannot convert an upload to a server path.");
        if (value is DateTime or DateTimeOffset or DateOnly) throw new InvalidOperationException("Database string comparison cannot convert a date object.");
        if (!value.GetType().IsValueType && value is not string && value.GetType().GetMethod(nameof(ToString), Type.EmptyTypes)?.DeclaringType == typeof(object))
            throw new InvalidOperationException("Database array comparison cannot convert a nonstringable object.");
        return Str.StringValue(value);
    }

    private sealed record DatabaseRule(bool Unique, string?[] Parameters, DatabaseRuleSnapshot? Builder = null) : INativeDatabaseRule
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
            return BindKeys(keys);
        }

        INativeDatabaseRule INativeDatabaseRule.Bind(string[] wildcardKeys) => BindKeys(wildcardKeys);

        private DatabaseRule BindKeys(string[] keys)
        {
            if (!Unique || keys.Length == 0) return this;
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
            return PassesCore(path, JsonData.ConvertJson(value), array, entries.Select(JsonData.ConvertJson).ToArray(), expected,
                attribute => ReadPath(run.Root, ParsePath(attribute).Select(segment => segment.Name).ToArray()),
                () => run.PresenceVerifier ??= run.ResolvePresence?.Invoke(), run.WildcardAttributes.Contains(JsonSerializer.Serialize(path)),
                candidate => candidate is JsonElement json ? ScalarText(json) : Str.StringValue(candidate));
        }

        bool INativeDatabaseRule.Passes(string[] path, object? value, Func<string, object?> readValue, Func<IPresenceVerifier?> resolveVerifier, bool wildcard, Func<object, string>? stringValue)
        {
            if (Parameters.Length == 0) throw new ArgumentException($"Validation rule {(Unique ? "unique" : "exists")} requires at least 1 parameters.");
            value = FilePolicy.NativePlain(value);
            var array = Arr.Accessible(value);
            var entries = array ? Arr.Entries(value!).Select(pair => pair.Value).ToArray() : [];
            var expected = !Unique && array ? entries.Select(entry => NativeDatabaseText(entry, stringValue)).Distinct(StringComparer.Ordinal).Count() : 1;
            var queryPath = path.Select(segment => segment.Replace(".", "__dot__" + DatabaseColumnPlaceholder, StringComparison.Ordinal)
                .Replace("*", "__asterisk__" + DatabaseColumnPlaceholder, StringComparison.Ordinal)).ToArray();
            return PassesCore(queryPath, value, array, entries, expected, readValue, resolveVerifier, wildcard, candidate =>
                {
                    if (Arr.Accessible(FilePolicy.NativePlain(candidate))) throw new InvalidOperationException("Unique ignore IDs cannot be arrays.");
                    return NativeDatabaseText(candidate, stringValue);
                });
        }

        private bool PassesCore(string[] path, object? value, bool array, object?[] entries, int expected,
            Func<string, object?> readValue, Func<IPresenceVerifier?> resolveVerifier, bool wildcard, Func<object?, string> textValue)
        {
            if (!Unique && expected == 0) return true;
            var target = Parameters[0] ?? "";
            var dot = target.IndexOf('.');
            var connection = Builder?.QualifiedTable is not null ? Builder.Connection : Builder?.Connection ?? (dot < 0 ? null : target[..dot]);
            var table = Builder?.QualifiedTable ?? (dot < 0 ? target : target[(dot + 1)..]);
            var column = Parameters.Length > 1 && Parameters[1] is { } supplied && supplied != "NULL" ? supplied :
                wildcard && !NumericString().IsMatch(path[^1]) ? path[^1] : string.Join('.', path);
            var extra = ExtraConditions();
            if (!Unique)
            {
                var existsVerifier = resolveVerifier() ?? throw new InvalidOperationException("Database validation requires an IPresenceVerifier.");
                return (array ? existsVerifier.GetMultiCount(table, column, entries, extra, connection) :
                    existsVerifier.GetCount(table, column, value, extra: extra, connectionName: connection)) >= expected;
            }

            object? ignore = null; string? idColumn = null;
            if (Parameters.Length > 2 && Parameters[2] is { } parameter)
            {
                idColumn = Parameters.Length > 3 ? Parameters[3] ?? "id" : "id";
                var match = Regex.Match(parameter, @"\[(.*)\]", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));
                var candidate = match.Success ? readValue(match.Groups[1].Value) : parameter;
                var text = candidate is null || candidate is JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } ? null : textValue(candidate);
                if (text is not null && !text.Equals("null", StringComparison.OrdinalIgnoreCase))
                {
                    var trimmed = PhpNumber.TrimFilter(text);
                    if (PhpNumber.IsFilterInteger(trimmed)) text = long.Parse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                    ignore = StripSlashes(text);
                }
            }
            var verifier = resolveVerifier() ?? throw new InvalidOperationException("Database validation requires an IPresenceVerifier.");
            return verifier.GetCount(table, column, value, ignore, idColumn, extra, connection) == 0;
        }

        private Dictionary<string, object?> ExtraConditions()
        {
            if (Builder is not null) return new(Builder.Conditions, StringComparer.Ordinal);
            var extra = new Dictionary<string, object?>(StringComparer.Ordinal);
            for (var index = Unique ? 4 : 2; index < Parameters.Length; index += 2)
            {
                var column = Parameters[index] ?? ""; var value = index + 1 < Parameters.Length ? Parameters[index + 1] : null;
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
