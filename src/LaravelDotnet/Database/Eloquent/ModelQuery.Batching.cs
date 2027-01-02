namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public bool Chunk(int count, Func<IReadOnlyList<T>, int, bool> callback)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count); ArgumentNullException.ThrowIfNull(callback);
        QueryBuilder.EnsureBatchOrder(Qualify(new T().KeyName));
        return QueryBatching.Chunk(count, QueryBuilder.GetOffset() ?? 0, QueryBuilder.GetLimit(),
            (skip, size) => Offset(skip).Limit(size).Get(), callback);
    }

    public bool Each(Func<T, int, bool> callback, int count = 1000)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return Chunk(count, (items, _) =>
        {
            for (var index = 0; index < items.Count; index++) if (!callback(items[index], index)) return false;
            return true;
        });
    }

    public IReadOnlyList<TResult> ChunkMap<TResult>(Func<T, TResult> callback, int count = 1000)
    {
        ArgumentNullException.ThrowIfNull(callback); var mapped = new List<TResult>();
        Chunk(count, (items, _) => { foreach (var item in items) mapped.Add(callback(item)); return true; });
        return mapped.AsReadOnly();
    }

    public IEnumerable<T> Lazy(int chunkSize = 1000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chunkSize);
        QueryBuilder.EnsureBatchOrder(Qualify(new T().KeyName));
        return QueryBatching.Lazy(chunkSize, QueryBuilder.GetOffset() ?? 0, QueryBuilder.GetLimit(),
            (skip, size) => Offset(skip).Limit(size).Get());
    }
}
