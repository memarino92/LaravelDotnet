namespace LaravelDotnet.Database.Eloquent;

public sealed partial class HasOneThroughRelation<T, TThrough> where T : Model, new() where TThrough : Model, new()
{
    public override HasOneThroughRelation<T, TThrough> OfMany(string? column = null, string aggregate = "max",
        Action<ModelQuery<T>>? configure = null, string? relation = null)
    { base.OfMany(column, aggregate, configure, relation); return this; }

    public override HasOneThroughRelation<T, TThrough> OfMany(IReadOnlyDictionary<string, string> columns,
        Action<ModelQuery<T>>? configure = null, string? relation = null)
    { base.OfMany(columns, configure, relation); return this; }

    public override HasOneThroughRelation<T, TThrough> LatestOfMany(string? column = null, string? relation = null)
    { base.LatestOfMany(column, relation); return this; }

    public override HasOneThroughRelation<T, TThrough> LatestOfMany(IEnumerable<string> columns, string? relation = null)
    { base.LatestOfMany(columns, relation); return this; }

    public override HasOneThroughRelation<T, TThrough> OldestOfMany(string? column = null, string? relation = null)
    { base.OldestOfMany(column, relation); return this; }

    public override HasOneThroughRelation<T, TThrough> OldestOfMany(IEnumerable<string> columns, string? relation = null)
    { base.OldestOfMany(columns, relation); return this; }
}
