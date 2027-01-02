using System.Collections;
using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    private static IEnumerable<(string Column, object? Value, bool JsonPatch)> PrepareUpdateValues(IReadOnlyDictionary<string, object?> values)
    {
        var groups = new Dictionary<string, object?>(StringComparer.Ordinal);
        var ordinary = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (column, value) in values)
        {
            if (!column.Contains("->", StringComparison.Ordinal)) ordinary[column] = value;
            else
            {
                var path = column[(column.IndexOf('.') + 1)..].Replace("->", ".", StringComparison.Ordinal);
                Arr.SetPath(groups, path, NormalizeJsonInput(value));
            }
        }
        foreach (var (column, value) in groups) ordinary[column] = value;
        foreach (var (column, original) in ordinary)
        {
            var value = NormalizeJsonInput(original);
            var patch = groups.ContainsKey(column);
            if (patch || value is IEnumerable and not string and not byte[])
                value = PhpJsonEncoding.Serialize(value!);
            else value = value switch
            {
                DateTime date => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                DateTimeOffset date => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " 00:00:00", _ => value
            };
            yield return (column, value, patch);
        }
    }
}
