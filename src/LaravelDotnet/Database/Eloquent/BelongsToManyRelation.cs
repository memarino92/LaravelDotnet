using System.Data.Common;
using System.Globalization;

namespace LaravelDotnet.Database.Eloquent;

public sealed class BelongsToManyRelation<T> : ModelQuery<T> where T : Model, new()
{
    private readonly DbConnection connection;
    private readonly DbTransaction? transaction;
    private readonly List<Action<SqliteQueryBuilder>> pivotConstraints = [];
    private readonly string relatedTable;
    private string pivotAccessor = "pivot";
    private string? createdAt;
    private string? updatedAt;
    public Model Parent { get; }
    public string PivotTable { get; }
    public string ForeignPivotKey { get; }
    public string RelatedPivotKey { get; }
    public string ParentKey { get; }
    public string RelatedKey { get; }
    public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    internal BelongsToManyRelation(Model parent, DbConnection connection, string table, string foreignPivotKey,
        string relatedPivotKey, string parentKey, string relatedKey, DbTransaction? transaction) : base(connection, transaction)
    {
        Parent = parent;
        PivotTable = table;
        ForeignPivotKey = foreignPivotKey;
        RelatedPivotKey = relatedPivotKey;
        ParentKey = parentKey;
        RelatedKey = relatedKey;
        this.connection = connection;
        this.transaction = transaction;
        relatedTable = new T().Table;
        QueryBuilder.Join(table, relatedTable + "." + relatedKey, table + "." + relatedPivotKey)
            .Where(table + "." + foreignPivotKey, parent.GetAttribute(parentKey))
            .WhereNotNull(table + "." + foreignPivotKey).Select(relatedTable + ".*");
        WithPivot(foreignPivotKey, relatedPivotKey);
    }

    public BelongsToManyRelation<T> WithPivot(params string[] columns)
    {
        foreach (var column in columns)
            QueryBuilder.AddSelect(PivotTable + "." + column + " as pivot_" + column);
        return this;
    }

    public BelongsToManyRelation<T> As(string accessor)
    { ArgumentException.ThrowIfNullOrEmpty(accessor); pivotAccessor = accessor; return this; }

    public BelongsToManyRelation<T> WithTimestamps(string createdAt = "created_at", string updatedAt = "updated_at")
    {
        ArgumentException.ThrowIfNullOrEmpty(createdAt);
        ArgumentException.ThrowIfNullOrEmpty(updatedAt);
        this.createdAt = createdAt;
        this.updatedAt = updatedAt;
        return WithPivot(createdAt, updatedAt);
    }

    public BelongsToManyRelation<T> WherePivot(string column, object? value) => WherePivot(column, "=", value);
    public BelongsToManyRelation<T> WherePivot(string column, string comparison, object? value)
    {
        QueryBuilder.Where(PivotTable + "." + column, comparison, value);
        pivotConstraints.Add(query => query.Where(column, comparison, value));
        return this;
    }

    public BelongsToManyRelation<T> OrderByPivot(string column, string direction = "asc")
    { QueryBuilder.OrderBy(PivotTable + "." + column, direction); return this; }

    protected override string QualifyColumn(string column) => relatedTable + "." + column;

    protected override T Hydrate(IReadOnlyDictionary<string, object?> row)
    {
        var attributes = row.Where(pair => !pair.Key.StartsWith("pivot_", StringComparison.Ordinal)).ToDictionary();
        var pivotValues = row.Where(pair => pair.Key.StartsWith("pivot_", StringComparison.Ordinal))
            .ToDictionary(pair => pair.Key[6..], pair => pair.Value, StringComparer.Ordinal);
        var model = base.Hydrate(attributes);
        model.SetRelation(pivotAccessor, Pivot.FromRow(PivotTable, ForeignPivotKey, RelatedPivotKey, pivotValues, createdAt, updatedAt, TimeProvider));
        return model;
    }

    private object? Id(object? value) => value is Model model ? model.GetAttribute(RelatedKey) : value;

    private string Timestamp() => TimeProvider.GetUtcNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private Dictionary<string, object?> AttachRecord(object? id, IReadOnlyDictionary<string, object?>? attributes)
    {
        var record = attributes?.ToDictionary() ?? new Dictionary<string, object?>();
        record[ForeignPivotKey] = Parent.GetAttribute(ParentKey);
        record[RelatedPivotKey] = Id(id);
        var now = Timestamp();
        if (createdAt is not null) record.TryAdd(createdAt, now);
        if (updatedAt is not null) record.TryAdd(updatedAt, now);
        return record;
    }

    public void Attach(object? id, IReadOnlyDictionary<string, object?>? attributes = null) =>
        new SqliteQueryBuilder(PivotTable).Insert(connection, AttachRecord(id, attributes), transaction);

    public void AttachMany<TId>(IEnumerable<TId> ids, IReadOnlyDictionary<string, object?>? attributes = null)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var rows = ids.Select(id => AttachRecord(id, attributes)).ToArray();
        if (rows.Length > 0) new SqliteQueryBuilder(PivotTable).Insert(connection, rows, transaction);
    }

    private SqliteQueryBuilder NewPivotQuery()
    {
        var query = new SqliteQueryBuilder(PivotTable).Where(ForeignPivotKey, Parent.GetAttribute(ParentKey));
        foreach (var apply in pivotConstraints) apply(query);
        return query;
    }

    public int Detach() => NewPivotQuery().Delete(connection, transaction: transaction);
    public int Detach(object? id) => NewPivotQuery().Where(RelatedPivotKey, Id(id)).Delete(connection, transaction: transaction);
    public int DetachMany<TId>(IEnumerable<TId> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return NewPivotQuery().WhereIn(RelatedPivotKey, ids.Select(id => Id(id))).Delete(connection, transaction: transaction);
    }

    public int UpdateExistingPivot(object? id, IReadOnlyDictionary<string, object?> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var values = attributes.ToDictionary();
        if (updatedAt is not null) values.TryAdd(updatedAt, Timestamp());
        return values.Count == 0 ? 0 : NewPivotQuery().Where(RelatedPivotKey, Id(id)).Update(connection, values, transaction);
    }

    public override T Create(IReadOnlyDictionary<string, object?> attributes) => Create(attributes, null);

    public T Create(IReadOnlyDictionary<string, object?> attributes, IReadOnlyDictionary<string, object?>? pivotAttributes)
    {
        var model = base.Create(attributes);
        if (model.Exists) Attach(model, pivotAttributes);
        return model;
    }

    public T? Save(T model, IReadOnlyDictionary<string, object?>? pivotAttributes = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.EventDispatcher ??= EventDispatcher;
        if (!model.Save(connection, transaction)) return null;
        Attach(model, pivotAttributes);
        return model;
    }
}
