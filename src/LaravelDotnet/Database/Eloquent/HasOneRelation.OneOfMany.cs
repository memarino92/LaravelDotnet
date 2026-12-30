namespace LaravelDotnet.Database.Eloquent;

public sealed partial class HasOneRelation<T> where T : Model, new()
{
    public override HasOneRelation<T> OfMany(string? column = null, string aggregate = "max",
        Action<ModelQuery<T>>? configure = null, string? relation = null)
    { base.OfMany(column, aggregate, configure, relation); return this; }

    public override HasOneRelation<T> OfMany(IReadOnlyDictionary<string, string> columns,
        Action<ModelQuery<T>>? configure = null, string? relation = null)
    { base.OfMany(columns, configure, relation); return this; }

    public override HasOneRelation<T> LatestOfMany(string? column = null, string? relation = null)
    { base.LatestOfMany(column, relation); return this; }

    public override HasOneRelation<T> LatestOfMany(IEnumerable<string> columns, string? relation = null)
    { base.LatestOfMany(columns, relation); return this; }

    public override HasOneRelation<T> OldestOfMany(string? column = null, string? relation = null)
    { base.OldestOfMany(column, relation); return this; }

    public override HasOneRelation<T> OldestOfMany(IEnumerable<string> columns, string? relation = null)
    { base.OldestOfMany(columns, relation); return this; }
}
