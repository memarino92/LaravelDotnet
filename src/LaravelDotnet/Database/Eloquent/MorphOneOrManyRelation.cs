using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract class MorphOneOrManyRelation<T> : HasOneOrManyRelation<T> where T : Model, new()
{
    public string MorphType { get; }
    public string MorphClass { get; }

    protected MorphOneOrManyRelation(Model parent, DbConnection connection, string typeColumn, string idColumn,
        string localKey, DbTransaction? transaction) : base(parent, connection, idColumn, localKey, transaction)
    {
        MorphType = typeColumn;
        MorphClass = parent.MorphClass;
        QueryBuilder.Where(Qualify(typeColumn), MorphClass);
    }

    protected MorphOneOrManyRelation(MorphOneOrManyRelation<T> source) : base(source)
    {
        MorphType = source.MorphType;
        MorphClass = source.MorphClass;
    }

    protected override void PrepareForCreate(T model)
    {
        base.PrepareForCreate(model);
        model.SetAttribute(MorphType, MorphClass);
    }

    protected override void PrepareUpsertRow(IDictionary<string, object?> row)
    {
        row[MorphType] = MorphClass;
        base.PrepareUpsertRow(row);
    }
}
