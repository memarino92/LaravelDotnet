namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    /// <summary>Removes all table rows and resets identity, bypassing model deletion events and scopes.</summary>
    public void Truncate() => QueryBuilder.Truncate(connection, transaction);

    private Func<ModelQuery<T>, int>? onDelete { get => queryState.onDelete; set => queryState.onDelete = value; }

    public int Update(IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        ApplyScopes();
        var model = new T();
        model.MergeCasts(queryCasts);
        return QueryBuilder.Update(connection, model.AddUpdatedAtValues(values, tableQualifier), transaction);
    }

    public int Delete()
    {
        if (onDelete is not null) return onDelete(this);
        var model = new T();
        if (model.UsesSoftDeletes)
            return Update(new Dictionary<string, object?> { [model.DeletedAtColumn] = model.FreshTimestampString() });
        ApplyScopes();
        return QueryBuilder.Delete(connection, transaction: transaction);
    }

    public int ForceDelete()
    {
        var query = QueryBuilder.Clone();
        query.ClearModelScopes();
        return query.Delete(connection, transaction: transaction);
    }

    public ModelQuery<T> OnDelete(Func<ModelQuery<T>, int> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        onDelete = callback;
        return this;
    }

    public int Restore()
    {
        EnsureSoftDeletes();
        WithTrashed();
        return Update(new Dictionary<string, object?> { [new T().DeletedAtColumn] = null });
    }

    public virtual int? Touch()
    {
        var model = new T();
        return model.UsesTimestamps() && model.UpdatedAtColumn is { } column ? TouchColumns([column], model) : null;
    }

    public int Touch(string column)
    {
        ArgumentException.ThrowIfNullOrEmpty(column);
        return TouchColumns([column], new T());
    }

    public int? Touch(IEnumerable<string> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var names = columns.ToArray();
        Array.ForEach(names, name => ArgumentException.ThrowIfNullOrEmpty(name));
        return names.Length == 0 ? Touch() : TouchColumns(names, new T());
    }

    internal int? TouchRelated()
    {
        var model = new T();
        if (Model.IsIgnoringTouch(model)) return null;
        var query = QueryBuilder.Clone();
        query.ClearModelScopes();
        return query.Update(connection, new Dictionary<string, object?>
        {
            [model.UpdatedAtColumn!] = model.FreshTimestampString()
        }, transaction);
    }

    private int TouchColumns(IEnumerable<string> columns, T model)
    {
        var timestamp = model.TouchTimestampString();
        var values = columns.Distinct(StringComparer.Ordinal).ToDictionary(column => column, _ => (object?)timestamp, StringComparer.Ordinal);
        ApplyScopes();
        return QueryBuilder.Update(connection, values, transaction);
    }
}
