using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract class ModelRelationQuery<T> : ModelQuery<T>, IModelRelation where T : Model, new()
{
    protected ModelRelationQuery(DbConnection connection, DbTransaction? transaction = null,
        string? alias = null, string scopePath = "r") : base(connection, transaction, alias, scopePath) { }

    protected ModelRelationQuery(ModelQuery<T> source) : base(source) { }

    public virtual object? GetResults() => Get();
    public override int? Touch() => TouchRelated();
}
