using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

internal sealed record NativeCompiledRules(Dictionary<string, object?[]> Rules, Dictionary<string, List<string>> ImplicitAttributes)
{
    internal string Binding(string attribute) => ImplicitAttributes.FirstOrDefault(pair => pair.Value.Contains(attribute, StringComparer.Ordinal)).Key ?? attribute;
    internal static object RuntimeRule(object? rule)
    {
        if (rule is null) return "";
        if (!Arr.Accessible(rule)) return rule;
        var values = Arr.Entries(rule).Select(pair => pair.Value).ToArray();
        if (values.Length == 0) return "";
        var name = NativeRuleDeclaration.ParameterText(values[0]);
        if (name.Length == 0 || values.Length == 1) return name;
        if (JsonValidator.NormalizeRuleName(name) is "regex" or "notregex") return name + ":" + NativeRuleDeclaration.ParameterText(values[1]);
        return new ParameterizedRuleSnapshot(values);
    }
}

internal sealed class NativeRuleCompilation(object data)
{
    private sealed class FrozenBundle(string declaration) : INativeRuleBundle { public override string ToString() => declaration; }
    private Dictionary<string, List<string>> implicitAttributes = new(StringComparer.Ordinal);

    internal static object? ProtectData(object? value)
    {
        if (value is System.Text.Json.JsonElement json) value = JsonData.ConvertJson(json);
        if (!Arr.Accessible(value)) return value;
        return Arr.IsList(value!) ? Arr.Entries(value!).Select(pair => ProtectData(pair.Value)).ToArray()
            : Arr.Entries(value!).ToDictionary(pair => JsonValidator.ProtectNativeLiteralKey(pair.Key), pair => ProtectData(pair.Value), StringComparer.Ordinal);
    }
    internal static string ProtectAttribute(string attribute) => attribute.Replace(@"\.", JsonValidator.ProtectNativeLiteralKey("."), StringComparison.Ordinal);
    internal static string RestoreAttribute(string attribute) => attribute.Replace(JsonValidator.ProtectNativeLiteralKey("."), @"\.", StringComparison.Ordinal)
        .Replace(JsonValidator.ProtectNativeLiteralKey("*"), @"\*", StringComparison.Ordinal);

    internal static object? Capture(object? value)
    {
        if (value is null or string or ForEachValidationRule or ConditionalValidationRules) return value;
        if (value is INativeRuleBundle bundle) return new FrozenBundle(bundle.ToString());
        if (Arr.Accessible(value)) return Arr.IsList(value) ? Arr.Entries(value).Select(pair => Capture(pair.Value)).ToArray()
            : Arr.Entries(value).ToDictionary(pair => pair.Key, pair => Capture(pair.Value), StringComparer.Ordinal);
        return NativeValidationDeclarations.Capture([value]).Single();
    }

    internal NativeCompiledRules Compile(IReadOnlyDictionary<string, object?> declarations, IReadOnlyDictionary<string, object?>? conditionData = null)
    {
        var conditions = conditionData ?? Map(data);
        var filtered = declarations.ToDictionary(pair => pair.Key, pair => Filter(pair.Value, conditions), StringComparer.Ordinal);
        var result = new OrderedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (var pair in filtered) result.Add(pair.Key, pair.Value);
        foreach (var (attribute, declaration) in filtered)
        {
            if (!attribute.Contains('*')) { result[attribute] = Explode(declaration, attribute); continue; }
            var gathered = Gather(attribute, data);
            var pattern = "^" + Regex.Escape(attribute).Replace(@"\*", @"[^.]*", StringComparison.Ordinal) + "\\z";
            foreach (var (key, value) in gathered)
            {
                if (!key.StartsWith(attribute, StringComparison.Ordinal) && !Regex.IsMatch(key, pattern, RegexOptions.CultureInvariant)) continue;
                if (declaration is ForEachValidationRule callback)
                {
                    var parent = key.LastIndexOf('.');
                    var context = Arr.Get(data, parent < 0 ? key : key[..parent]);
                    var compiled = CompileCallback(callback, key, value, gathered, context);
                    MergeGroups(compiled.ImplicitAttributes);
                    AddGroup(attribute, key);
                    foreach (var field in compiled.Rules) Merge(result, field.Key, field.Value);
                }
                else { AddGroup(attribute, key); Merge(result, key, declaration); }
            }
            result.Remove(attribute);
        }
        return new(result.ToDictionary(pair => pair.Key, pair => pair.Value as object?[] ?? Explode(pair.Value, pair.Key), StringComparer.Ordinal), implicitAttributes);
    }

    private NativeCompiledRules CompileCallback(ForEachValidationRule callback, string attribute, object? value, IReadOnlyDictionary<string, object?> gathered, object? context)
    {
        var rules = callback.Invoke(value, attribute, gathered, context);
        return CompileAttribute(attribute, rules, gathered);
    }

    internal static NativeCompiledRules CompileAttribute(string attribute, object? rules, IReadOnlyDictionary<string, object?> gathered)
    {
        var nested = rules is not null && Arr.Accessible(rules) && !Arr.IsList(rules)
            ? Arr.Entries(rules).ToDictionary(pair => attribute + "." + pair.Key, pair => pair.Value, StringComparer.Ordinal)
            : new Dictionary<string, object?> { [attribute] = rules };
        return new NativeRuleCompilation(Arr.Undot(gathered)).Compile(nested, gathered);
    }

    private object?[] Explode(object? declaration, string attribute)
    {
        if (declaration is string text) return text.Split('|').Cast<object>().ToArray();
        if (declaration is INativeRuleBundle bundle) return bundle.ToString().Split('|').Cast<object>().ToArray();
        if (declaration is ForEachValidationRule callback)
        {
            return PrepareCallback(callback, attribute) ?? [];
        }
        if (declaration is null) return [];
        if (Arr.Accessible(declaration)) return Arr.Entries(declaration).SelectMany(pair =>
        {
            if (pair.Value is INativeRuleBundle nested) return nested.ToString().Split('|').Cast<object?>();
            if (pair.Value is ForEachValidationRule item) return new object?[] { PrepareCallback(item, attribute) };
            return new[] { Prepare(pair.Value) };
        }).ToArray();
        return [Prepare(declaration)];
    }

    private object?[]? PrepareCallback(ForEachValidationRule callback, string attribute) =>
        CompileCallback(callback, attribute, Arr.TryKey(data, attribute, out var value) ? value : null, Arr.Dot(data), data).Rules.GetValueOrDefault(attribute);

    private static object? Prepare(object? value) => value switch
    {
        IParameterizedValidationRule rule => new ParameterizedRuleSnapshot(rule.ToArray()),
        INativeStringRule rule => rule.ToString(), _ => value
    };

    private void Merge(OrderedDictionary<string, object?> result, string attribute, object? rules)
    {
        // Laravel merges wildcard results through a one-field parser keyed at zero.
        var addition = Explode(rules, "0");
        result[attribute] = result.TryGetValue(attribute, out var existing) ? [.. Explode(existing, attribute), .. addition] : addition;
    }

    private static object? Filter(object? rules, IReadOnlyDictionary<string, object?> data)
    {
        object? Select(ConditionalValidationRules conditional) => conditional.Select(data);
        if (rules is ConditionalValidationRules condition) return Tokens(Select(condition)).Where(Arr.Truthy).ToArray();
        if (rules is null || !Arr.Accessible(rules)) return rules;
        return Arr.Entries(rules).SelectMany(pair => pair.Value is ConditionalValidationRules conditional ? Tokens(Select(conditional)).Where(Arr.Truthy) : [pair.Value]).ToArray();
    }
    private static IEnumerable<object?> Tokens(object? value) => value switch
    {
        string text => text.Split('|'), null => [], _ when Arr.Accessible(value) => Arr.Entries(value).Select(pair => pair.Value), _ => [value]
    };
    private static IReadOnlyDictionary<string, object?> Map(object value) => Arr.Entries(value).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private void AddGroup(string attribute, string key)
    {
        if (!implicitAttributes.TryGetValue(attribute, out var values)) implicitAttributes[attribute] = values = [];
        values.Add(key);
    }
    private void MergeGroups(Dictionary<string, List<string>> local)
    {
        var merged = local.ToDictionary(pair => pair.Key, pair => new List<string>(pair.Value), StringComparer.Ordinal);
        foreach (var pair in implicitAttributes)
            if (merged.TryGetValue(pair.Key, out var values)) values.AddRange(pair.Value); else merged[pair.Key] = new(pair.Value);
        implicitAttributes = merged;
    }

    private static Dictionary<string, object?> Gather(string attribute, object master)
    {
        var prefix = attribute[..attribute.IndexOf('*')].TrimEnd('.');
        if (prefix == "0") prefix = "";
        var initialized = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (prefix.Length == 0) initialized = Map(master).ToDictionary(pair => pair.Key, pair => Arr.Copy(pair.Value), StringComparer.Ordinal);
        else if (Arr.TryGet(master, prefix, out var value)) Arr.SetPath(initialized, prefix, Arr.Copy(value));
        var prepared = attribute.EndsWith('*') ? initialized : Initialize(initialized, attribute.Split('.'), 0);
        var gathered = Arr.Dot(prepared!);
        var pattern = "^" + Regex.Escape(attribute).Replace(@"\*", @"[^.]*", StringComparison.Ordinal);
        var keys = gathered.Keys.Select(key => Regex.Match(key, pattern, RegexOptions.CultureInvariant)).Where(match => match.Success).Select(match => match.Value).Distinct(StringComparer.Ordinal).ToArray();
        var extracted = keys.Select(key => new KeyValuePair<string, object?>(key, Arr.Get(master, key)));
        var merged = new Dictionary<string, object?>(StringComparer.Ordinal); var numeric = 0;
        foreach (var pair in gathered.Concat(extracted))
        {
            var key = Arr.TryNumericKey(pair.Key, out _) ? (numeric++).ToString(System.Globalization.CultureInfo.InvariantCulture) : pair.Key;
            merged[key] = pair.Value;
        }
        return merged;
    }

    private static object? Initialize(object? node, string[] path, int depth)
    {
        if (depth == path.Length) return null;
        var key = path[depth];
        if (key == "*")
        {
            if (!Arr.Accessible(node)) return Array.Empty<object?>();
            return Rebuild(Arr.Entries(node!).Select(pair => new KeyValuePair<string, object?>(pair.Key, Initialize(pair.Value, path, depth + 1))));
        }
        if (node is not null && !Arr.Accessible(node) && node is not (string or char or bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal)) return node;
        var entries = Arr.Accessible(node) ? Arr.Entries(node!).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal) : new Dictionary<string, object?>();
        entries.TryGetValue(key, out var child); entries[key] = Initialize(child, path, depth + 1);
        return Rebuild(entries);
    }
    private static object Rebuild(IEnumerable<KeyValuePair<string, object?>> entries)
    {
        var map = entries.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        return Arr.IsList(map) ? map.Values.ToArray() : map;
    }
}
