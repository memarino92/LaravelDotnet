using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed class MorphToManyRelation<T> : BelongsToManyRelation<T> where T : Model, new()
{
    public override MorphToManyRelation<T> Clone() => (MorphToManyRelation<T>)base.Clone();

    public new MorphToManyRelation<T> Named(string name, string? inverseName = null)
    { base.Named(name, inverseName); return this; }

    public override MorphToManyRelation<T> WithAttributes(string attribute, object? value, bool asConditions = true)
    { base.WithAttributes(attribute, value, asConditions); return this; }

    public override MorphToManyRelation<T> WithAttributes(IReadOnlyDictionary<string, object?> attributes, bool asConditions = true)
    { base.WithAttributes(attributes, asConditions); return this; }

    public override MorphToManyRelation<T> WithPivotValue(string column, object? value)
    { base.WithPivotValue(column, value); return this; }

    public override MorphToManyRelation<T> WithPivotValue(IReadOnlyDictionary<string, object?> values)
    { base.WithPivotValue(values); return this; }

    public string MorphType { get; }
    public string MorphClass { get; }
    public bool IsInverse { get; }

    private MorphToManyRelation(Model parent, DbConnection connection, string table, string foreignPivotKey,
        string relatedPivotKey, string parentKey, string relatedKey, string morphType, bool inverse,
        DbTransaction? transaction, bool constrainParent, string? queryAlias, string scopePath) : base(parent, connection, table, foreignPivotKey,
            relatedPivotKey, parentKey, relatedKey, transaction, constrainParent, queryAlias, scopePath)
    {
        IsInverse = inverse;
        MorphType = morphType;
        MorphClass = inverse ? new T().MorphClass : parent.MorphClass;
        WherePivot(MorphType, MorphClass);
        WithPivot(MorphType);
    }

    internal static MorphToManyRelation<T> CreateMorphRelation(Model parent, DbConnection connection, string name,
        string? table, string? foreignPivotKey, string? relatedPivotKey, string? parentKey, string? relatedKey,
        string? typeColumn, bool inverse, DbTransaction? transaction, bool constrainParent = true,
        string? queryAlias = null, string scopePath = "r")
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var related = new T();
        return new(parent, connection, table ?? LaravelDotnet.Support.Str.Plural(name),
            foreignPivotKey ?? (inverse ? parent.GetForeignKey() : name + "_id"),
            relatedPivotKey ?? (inverse ? name + "_id" : related.GetForeignKey()), parentKey ?? parent.KeyName,
            relatedKey ?? related.KeyName, typeColumn ?? name + "_type", inverse, transaction, constrainParent, queryAlias, scopePath)
            { EventDispatcher = parent.EventDispatcher };
    }

    protected override Dictionary<string, object?> AttachRecord(object? id, IReadOnlyDictionary<string, object?>? attributes)
    {
        var record = base.AttachRecord(id, attributes);
        record[MorphType] = MorphClass;
        return record;
    }

    protected override Pivot NewPivot(IReadOnlyDictionary<string, object?> values) =>
        base.NewPivot(values).SetMorphScope(MorphType, MorphClass);
}
