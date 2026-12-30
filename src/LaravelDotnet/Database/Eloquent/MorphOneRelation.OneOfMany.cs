namespace LaravelDotnet.Database.Eloquent;

public sealed partial class MorphOneRelation<T> where T : Model, new()
{
    public override MorphOneRelation<T> OfMany(string? column = null, string aggregate = "max",
        Action<ModelQuery<T>>? configure = null, string? relation = null)
    { base.OfMany(column, aggregate, configure, relation); return this; }

    public override MorphOneRelation<T> OfMany(IReadOnlyDictionary<string, string> columns,
        Action<ModelQuery<T>>? configure = null, string? relation = null)
    { base.OfMany(columns, configure, relation); return this; }

    public override MorphOneRelation<T> LatestOfMany(string? column = null, string? relation = null)
    { base.LatestOfMany(column, relation); return this; }

    public override MorphOneRelation<T> LatestOfMany(IEnumerable<string> columns, string? relation = null)
    { base.LatestOfMany(columns, relation); return this; }

    public override MorphOneRelation<T> OldestOfMany(string? column = null, string? relation = null)
    { base.OldestOfMany(column, relation); return this; }

    public override MorphOneRelation<T> OldestOfMany(IEnumerable<string> columns, string? relation = null)
    { base.OldestOfMany(columns, relation); return this; }
}
