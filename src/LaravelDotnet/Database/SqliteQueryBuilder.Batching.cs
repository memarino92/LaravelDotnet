using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public long? GetLimit() => HasUnions ? unionLimit : limit;
    public long? GetOffset() => HasUnions ? unionOffset : offset;

    internal void EnsureBatchOrder(string? defaultOrder = null)
    {
        if (orders.Count > 0 || unionOrders.Count > 0) return;
        if (defaultOrder is null) throw new InvalidOperationException("Chunked queries require an orderBy clause.");
        OrderBy(defaultOrder);
    }

    public bool Chunk(DbConnection connection, int count, Func<IReadOnlyList<IReadOnlyDictionary<string, object?>>, int, bool> callback, DbTransaction? transaction = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count); ArgumentNullException.ThrowIfNull(callback);
        EnsureBatchOrder();
        return QueryBatching.Chunk(count, GetOffset() ?? 0, GetLimit(),
            (skip, size) => Offset(skip).Limit(size).Get(connection, transaction: transaction), callback);
    }

    public bool Each(DbConnection connection, Func<IReadOnlyDictionary<string, object?>, int, bool> callback, int count = 1000, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return Chunk(connection, count, (items, _) =>
        {
            for (var index = 0; index < items.Count; index++) if (!callback(items[index], index)) return false;
            return true;
        }, transaction);
    }

    public IReadOnlyList<TResult> ChunkMap<TResult>(DbConnection connection, Func<IReadOnlyDictionary<string, object?>, TResult> callback, int count = 1000, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(callback); var mapped = new List<TResult>();
        Chunk(connection, count, (items, _) => { foreach (var item in items) mapped.Add(callback(item)); return true; }, transaction);
        return mapped.AsReadOnly();
    }

    public IEnumerable<IReadOnlyDictionary<string, object?>> Lazy(DbConnection connection, int chunkSize = 1000, DbTransaction? transaction = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chunkSize); EnsureBatchOrder();
        return QueryBatching.Lazy(chunkSize, GetOffset() ?? 0, GetLimit(),
            (skip, size) => Offset(skip).Limit(size).Get(connection, transaction: transaction));
    }
}
