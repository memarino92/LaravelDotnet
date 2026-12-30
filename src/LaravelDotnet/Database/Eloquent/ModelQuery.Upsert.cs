namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public int Upsert(IReadOnlyDictionary<string, object?> values, string uniqueBy, IEnumerable<string>? updateColumns = null) =>
        Upsert(values, [uniqueBy], updateColumns);

    public int Upsert(IReadOnlyDictionary<string, object?> values, IEnumerable<string> uniqueBy, IEnumerable<string>? updateColumns = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(uniqueBy);
        return values.Count == 0 ? 0 : Upsert([values], uniqueBy, updateColumns);
    }

    public int Upsert(IEnumerable<IReadOnlyDictionary<string, object?>> values, string uniqueBy, IEnumerable<string>? updateColumns = null) =>
        Upsert(values, [uniqueBy], updateColumns);

    public int Upsert(IEnumerable<IReadOnlyDictionary<string, object?>> values, IEnumerable<string> uniqueBy, IEnumerable<string>? updateColumns = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(uniqueBy);
        var rows = values.Select(row =>
        {
            var copy = new Dictionary<string, object?>(row, StringComparer.Ordinal);
            PrepareUpsertRow(copy);
            return copy;
        }).ToArray();
        if (rows.Length == 0) return 0;

        // Infer updates before generated columns are added, as Laravel does.
        var updates = updateColumns?.ToList() ?? rows[0].Keys.ToList();
        var model = new T();
        if (model.UsesUniqueIds)
            foreach (var column in model.UniqueIds)
            {
                ArgumentException.ThrowIfNullOrEmpty(column);
                foreach (var row in rows)
                    if (!row.ContainsKey(column)) row[column] = model.NewUniqueId();
            }
        if (model.UsesTimestamps())
        {
            var timestamp = model.FreshTimestampString();
            foreach (var column in new[] { model.CreatedAtColumn, model.UpdatedAtColumn }.OfType<string>().Where(column => column.Length > 0))
                foreach (var row in rows) row.TryAdd(column, timestamp);
            if (model.UpdatedAtColumn is { } updated && !updates.Contains(updated, StringComparer.Ordinal)) updates.Add(updated);
        }
        ApplyScopes();
        return QueryBuilder.Upsert(connection, rows, uniqueBy, updates, transaction);
    }

    protected virtual void PrepareUpsertRow(IDictionary<string, object?> row) { }
}
