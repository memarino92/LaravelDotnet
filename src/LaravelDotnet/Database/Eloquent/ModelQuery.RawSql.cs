namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    /// <summary>Applies model scopes and returns SQL with escaped binding literals.</summary>
    public string ToRawSql()
    {
        ApplyScopes();
        return QueryBuilder.ToRawSql();
    }
}
