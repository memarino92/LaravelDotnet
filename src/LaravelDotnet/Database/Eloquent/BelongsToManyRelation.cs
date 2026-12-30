using System.Data.Common;
using System.Globalization;

namespace LaravelDotnet.Database.Eloquent;

public partial class BelongsToManyRelation<T> : ModelRelationQuery<T> where T : Model, new()
{
    public override BelongsToManyRelation<T> Clone() => (BelongsToManyRelation<T>)base.Clone();

    public override int? Touch()
    {
        var model = new T();
        if (Model.IsIgnoringTouch(model)) return null;
        var ids = CurrentIds();
        if (ids.Length == 0) return 0;
        var query = new ModelQuery<T>(connection, transaction);
        query.QueryBuilder.WhereIn(RelatedKey, ids);
        return query.Update(new Dictionary<string, object?> { [model.UpdatedAtColumn!] = model.FreshTimestampString() });
    }

    protected override void RebindTransaction(DbTransaction transaction)
    {
        base.RebindTransaction(transaction);
        this.transaction = transaction;
    }

    private readonly DbConnection connection;
    private DbTransaction? transaction;
    private List<Action<SqliteQueryBuilder>> pivotConstraints = [];
    private readonly string relatedTable;
    private string pivotAccessor = "pivot";
    internal string PivotAccessor => pivotAccessor;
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
        string relatedPivotKey, string parentKey, string relatedKey, DbTransaction? transaction,
        bool constrainParent = true, string? queryAlias = null, string scopePath = "r") : base(connection, transaction, queryAlias, scopePath)
    {
        Parent = parent;
        PivotTable = table;
        ForeignPivotKey = foreignPivotKey;
        RelatedPivotKey = relatedPivotKey;
        ParentKey = parentKey;
        RelatedKey = relatedKey;
        this.connection = connection;
        this.transaction = transaction;
        relatedTable = QueryTable;
        QueryBuilder.Join(table, relatedTable + "." + relatedKey, table + "." + relatedPivotKey)
            .WhereNotNull(table + "." + foreignPivotKey).Select(relatedTable + ".*");
        if (constrainParent) QueryBuilder.Where(table + "." + foreignPivotKey, parent.GetAttribute(parentKey));
        WithPivot(foreignPivotKey, relatedPivotKey);
    }

    internal static BelongsToManyRelation<T> CreateRelation(Model parent, DbConnection connection, string? table,
        string? foreignPivotKey, string? relatedPivotKey, string? parentKey, string? relatedKey,
        DbTransaction? transaction, bool constrainParent = true, string? queryAlias = null, string scopePath = "r")
    {
        var related = new T();
        table ??= string.Join("_", new[] { Model.SnakeName(parent.GetType().Name), Model.SnakeName(typeof(T).Name) }
            .Order(StringComparer.Ordinal));
        return new(parent, connection, table, foreignPivotKey ?? parent.GetForeignKey(),
            relatedPivotKey ?? related.GetForeignKey(), parentKey ?? parent.KeyName, relatedKey ?? related.KeyName,
            transaction, constrainParent, queryAlias, scopePath) { EventDispatcher = parent.EventDispatcher };
    }

    protected override void CopyCloneState()
    {
        base.CopyCloneState();
        pivotConstraints = new(pivotConstraints);
        pivotValues = new(pivotValues, StringComparer.Ordinal);
        quietWriteDepth = 0;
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
        model.SetRelation(pivotAccessor, NewPivot(pivotValues));
        return model;
    }

    protected virtual Pivot NewPivot(IReadOnlyDictionary<string, object?> values) =>
        Pivot.FromRow(PivotTable, ForeignPivotKey, RelatedPivotKey, values, createdAt, updatedAt, TimeProvider);

    private object? Id(object? value) => value is Model model ? model.GetAttribute(RelatedKey) : value;

    private string Timestamp() => TimeProvider.GetUtcNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    protected virtual Dictionary<string, object?> AttachRecord(object? id, IReadOnlyDictionary<string, object?>? attributes)
    {
        var record = new Dictionary<string, object?>(pivotValues, StringComparer.Ordinal);
        if (attributes is not null)
            foreach (var (name, value) in attributes) record[name] = value;
        record[ForeignPivotKey] = Parent.GetAttribute(ParentKey);
        record[RelatedPivotKey] = Id(id);
        var now = Timestamp();
        if (createdAt is not null) record.TryAdd(createdAt, now);
        if (updatedAt is not null) record.TryAdd(updatedAt, now);
        return record;
    }

    public void Attach(object? id, IReadOnlyDictionary<string, object?>? attributes = null, bool touch = true)
    {
        new SqliteQueryBuilder(PivotTable).Insert(connection, AttachRecord(id, attributes), transaction);
        if (touch) TouchIfTouching();
    }

    public void AttachMany<TId>(IEnumerable<TId> ids, IReadOnlyDictionary<string, object?>? attributes = null, bool touch = true)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var rows = ids.Select(id => AttachRecord(id, attributes)).ToArray();
        if (rows.Length > 0) new SqliteQueryBuilder(PivotTable).Insert(connection, rows, transaction);
        if (touch) TouchIfTouching();
    }

    private SqliteQueryBuilder NewPivotQuery()
    {
        var query = new SqliteQueryBuilder(PivotTable).Where(ForeignPivotKey, Parent.GetAttribute(ParentKey));
        foreach (var apply in pivotConstraints) apply(query);
        return query;
    }

    public int Detach(bool touch = true) => DetachQuery(NewPivotQuery(), touch);
    public int Detach(object? id, bool touch = true) => DetachQuery(NewPivotQuery().Where(RelatedPivotKey, Id(id)), touch);
    public int DetachMany<TId>(IEnumerable<TId> ids, bool touch = true)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var keys = ids.Select(id => Id(id)).ToArray();
        return keys.Length == 0 ? 0 : DetachQuery(NewPivotQuery().WhereIn(RelatedPivotKey, keys), touch);
    }

    private int DetachQuery(SqliteQueryBuilder query, bool touch)
    {
        var count = query.Delete(connection, transaction: transaction);
        if (touch) TouchIfTouching();
        return count;
    }

    public int UpdateExistingPivot(object? id, IReadOnlyDictionary<string, object?> attributes, bool touch = true)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var values = attributes.ToDictionary();
        if (updatedAt is not null) values.TryAdd(updatedAt, Timestamp());
        var count = values.Count == 0 ? 0 : NewPivotQuery().Where(RelatedPivotKey, Id(id)).Update(connection, values, transaction);
        if (touch) TouchIfTouching();
        return count;
    }

    public override T Create(IReadOnlyDictionary<string, object?> attributes) => Create(attributes, null);

    public T Create(IReadOnlyDictionary<string, object?> attributes, IReadOnlyDictionary<string, object?>? pivotAttributes, bool touch = true)
    {
        var model = NewModelInstance(attributes, prepare: true);
        SaveRelatedModel(model);
        if (model.Exists) Attach(model, pivotAttributes, touch);
        return model;
    }

    public T? Save(T model, IReadOnlyDictionary<string, object?>? pivotAttributes = null, bool touch = true)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.EventDispatcher ??= EventDispatcher;
        if (!SaveRelatedModel(model)) return null;
        Attach(model, pivotAttributes, touch);
        return model;
    }

    private object? NormalizeId(object? value)
    {
        value = Id(value);
        var related = new T();
        if (RelatedKey == related.KeyName && related.Incrementing &&
            long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var integer)) return integer;
        return value;
    }

    private static string KeyToken(object? key) => Convert.ToString(key, CultureInfo.InvariantCulture) ?? "";

    private Dictionary<string, PivotRecord> FormatRecords(IEnumerable<PivotRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var result = new Dictionary<string, PivotRecord>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            var id = NormalizeId(record.Id);
            result[KeyToken(id)] = new(id, record.Attributes);
        }
        return result;
    }

    private object?[] CurrentIds() => NewPivotQuery().Select(RelatedPivotKey).Get(connection, transaction: transaction)
        .Select(row => NormalizeId(row[RelatedPivotKey])).ToArray();

    public PivotChanges Sync<TId>(IEnumerable<TId> ids, bool detaching = true)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return SyncRecords(ids.Select(id => new PivotRecord(id)), detaching);
    }

    public PivotChanges SyncWithoutDetaching<TId>(IEnumerable<TId> ids) => Sync(ids, false);

    public PivotChanges SyncWithPivotValues<TId>(IEnumerable<TId> ids,
        IReadOnlyDictionary<string, object?> attributes, bool detaching = true)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(attributes);
        return SyncRecords(ids.Select(id => new PivotRecord(id, attributes)), detaching);
    }

    public PivotChanges SyncRecords(IEnumerable<PivotRecord> records, bool detaching = true)
    {
        var desired = FormatRecords(records);
        if (desired.Count == 0 && !detaching) return new([], [], []);
        var current = CurrentIds();
        var currentKeys = current.Select(KeyToken).ToHashSet(StringComparer.Ordinal);
        var detached = detaching ? current.Where(id => !desired.ContainsKey(KeyToken(id))).ToArray() : [];
        if (detached.Length > 0) DetachMany(detached, touch: false);
        var attached = new List<object?>();
        var updated = new List<object?>();
        foreach (var (key, record) in desired)
        {
            if (!currentKeys.Contains(key))
            {
                Attach(record.Id, record.Attributes, touch: false);
                attached.Add(record.Id);
            }
            else if (record.Attributes is { Count: > 0 } && UpdateExistingPivot(record.Id, record.Attributes, touch: false) > 0)
                updated.Add(record.Id);
        }
        if (attached.Count > 0 || detached.Length > 0 || updated.Count > 0) TouchIfTouching();
        return new(attached.ToArray(), detached, updated.ToArray());
    }

    public PivotToggleChanges Toggle<TId>(IEnumerable<TId> ids, bool touch = true)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return ToggleRecords(ids.Select(id => new PivotRecord(id)), touch);
    }

    public PivotToggleChanges ToggleRecords(IEnumerable<PivotRecord> records, bool touch = true)
    {
        var desired = FormatRecords(records);
        if (desired.Count == 0) return new([], []);
        var detached = CurrentIds().Where(id => desired.ContainsKey(KeyToken(id))).ToArray();
        if (detached.Length > 0) DetachMany(detached, touch: false);
        var detachedKeys = detached.Select(KeyToken).ToHashSet(StringComparer.Ordinal);
        var attached = new List<object?>();
        foreach (var (key, record) in desired)
            if (!detachedKeys.Contains(key))
            {
                Attach(record.Id, record.Attributes, touch: false);
                attached.Add(record.Id);
            }
        if (touch && (attached.Count > 0 || detached.Length > 0)) TouchIfTouching();
        return new(attached.ToArray(), detached);
    }
}
