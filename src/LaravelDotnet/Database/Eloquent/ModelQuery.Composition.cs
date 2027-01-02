namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> FromSub(SqliteQueryBuilder query, string alias)
    {
        QueryBuilder.FromSub(query, alias);
        return this;
    }

    public ModelQuery<T> FromSub<TOther>(ModelQuery<TOther> query, string alias) where TOther : Model, new()
    {
        ArgumentNullException.ThrowIfNull(query);
        return FromSub(query.ToBase(), alias);
    }

    /// <summary>Returns an independent SQL query with this model's read preparation and scopes applied.</summary>
    public SqliteQueryBuilder ToBase()
    {
        var query = CopyQuery(notify: false);
        query.PrepareForRead();
        query.ApplyScopes();
        return query.QueryBuilder;
    }

    public ModelQuery<T> Union(SqliteQueryBuilder query, bool all = false)
    {
        QueryBuilder.Union(query, all);
        return this;
    }

    public ModelQuery<T> Union<TOther>(ModelQuery<TOther> query, bool all = false) where TOther : Model, new()
    {
        ArgumentNullException.ThrowIfNull(query);
        return Union(query.ToBase(), all);
    }

    public ModelQuery<T> UnionAll(SqliteQueryBuilder query) => Union(query, all: true);
    public ModelQuery<T> UnionAll<TOther>(ModelQuery<TOther> query) where TOther : Model, new() => Union(query, all: true);
}
