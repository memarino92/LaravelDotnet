using System.Text.Json;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private void PrepareConditionalRules(ValidationRun run)
    {
        var indexes = new Dictionary<string, int>(StringComparer.Ordinal);
        var resolved = new List<ResolvedField>();
        void Add(ResolvedField source)
        {
            var bound = BindField(source.Field, source.Path);
            var identity = JsonSerializer.Serialize(source.Path);
            if (!indexes.TryGetValue(identity, out var index))
            {
                indexes.Add(identity, resolved.Count);
                resolved.Add(new(bound, source.Path));
                return;
            }
            var existing = resolved[index];
            resolved[index] = new(new Field(existing.Field.Path, [.. existing.Field.Rules, .. bound.Rules],
                existing.Field.ConvertsBoolean || bound.ConvertsBoolean, existing.Field.NativeNumeric || bound.NativeNumeric,
                existing.Field.NativeArray || bound.NativeArray, existing.Field.NativeDateFormat ?? bound.NativeDateFormat, existing.Field.NativePrunableArray || bound.NativePrunableArray), existing.Path);
        }

        foreach (var source in run.Resolved) Add(source);
        if (conditions.Length > 0)
        {
            // Predicates run before field validation and share an owned snapshot of the original input.
            var snapshot = run.Root.Clone();
            foreach (var condition in conditions)
                foreach (var field in condition.Fields)
                {
                    var expansion = new ValidationRun(snapshot, [field], run.Messages);
                    Visit(field, 0, new string[field.Path.Length], snapshot, expansion);
                    run.WildcardAttributes.UnionWith(expansion.WildcardAttributes);
                    foreach (var source in expansion.Resolved)
                    {
                        var itemPath = field.Path[^1].Wildcard || source.Path.Length == 1 ? source.Path : source.Path[..^1];
                        var context = new JsonConditionalValidationContext(snapshot, ReadPath(snapshot, itemPath),
                            ReadPath(snapshot, source.Path), string.Join('.', source.Path));
                        if (condition.Predicate(context)) Add(source);
                    }
                }
        }
        run.Resolved.Clear();
        run.Resolved.AddRange(resolved);
        run.Fields = resolved.Select(source => source.Field).ToArray();
    }

    private static Field BindField(Field source, string[] path)
    {
        Segment[] BindPath(Segment[] reference) => ResolveOtherPath(reference, source, path).Select(key => new Segment(key, false)).ToArray();
        var rules = source.Rules.Select(check => check with
        {
            Others = check.Others?.Select(BindPath).ToArray(),
            Condition = check.Condition is { } condition ? new ValueCondition(BindPath(condition.Other), condition.Values) : null,
            DistinctPath = check.Kind == Rule.Distinct ? source.Path : check.DistinctPath,
            Database = check.Database?.Bind(source, path),
            NativeBindingPath = check.Custom is not null ? check.NativeBindingPath ?? source.Path : check.NativeBindingPath,
            Parameters = check.Custom?.IsDependent == true ? check.Parameters!.Select(parameter => (string?)string.Join('.',
                ResolveOtherPath(ParsePath(parameter ?? ""), source, path).Select(key => key.Replace(".", @"\.").Replace("*", @"\*")))).ToArray() : check.Parameters
        }).ToArray();
        return new(path.Select(key => new Segment(key, false)).ToArray(), rules, source.ConvertsBoolean, source.NativeNumeric, source.NativeArray, source.NativeDateFormat, source.NativePrunableArray);
    }
}
