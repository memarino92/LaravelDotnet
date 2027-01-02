namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public IEnumerable<T> Cursor()
    {
        PrepareForRead();
        ApplyScopes();
        return HydrateCursor(QueryBuilder.Cursor(connection, transaction));
    }

    private IEnumerable<T> HydrateCursor(IEnumerable<IReadOnlyDictionary<string, object?>> rows)
    {
        foreach (var row in rows) yield return Hydrate(row);
    }
}
