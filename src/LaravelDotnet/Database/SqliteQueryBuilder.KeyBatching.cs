using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    internal void EnsureKeyBatchSource()
    {
        if (HasUnions) throw new InvalidOperationException("Key-based batches over unions require a FromSub source.");
    }
    public bool ChunkById(DbConnection connection, int count, Func<IReadOnlyList<IReadOnlyDictionary<string, object?>>, int, bool> callback,
        string? column = null, string? alias = null, DbTransaction? transaction = null) => OrderedChunkById(connection, count, callback, column, alias, false, transaction);
    public bool ChunkByIdDesc(DbConnection connection, int count, Func<IReadOnlyList<IReadOnlyDictionary<string, object?>>, int, bool> callback,
        string? column = null, string? alias = null, DbTransaction? transaction = null) => OrderedChunkById(connection, count, callback, column, alias, true, transaction);
    public bool OrderedChunkById(DbConnection connection, int count, Func<IReadOnlyList<IReadOnlyDictionary<string, object?>>, int, bool> callback,
        string? column = null, string? alias = null, bool descending = false, DbTransaction? transaction = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count); ArgumentNullException.ThrowIfNull(callback);
        EnsureKeyBatchSource();
        column ??= "id"; alias ??= column; var skip = GetOffset();
        return KeyQueryBatching.Chunk(count, GetLimit(), (last, size, page) => ReadKeyBatch(connection, transaction, column, skip, last, size, page, descending),
            row => row.GetValueOrDefault(alias), alias, callback);
    }
    public bool EachById(DbConnection connection, Func<IReadOnlyDictionary<string, object?>, long, bool> callback, int count = 1000,
        string? column = null, string? alias = null, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return ChunkById(connection, count, (items, page) =>
        {
            for (var index = 0; index < items.Count; index++) if (!callback(items[index], checked(((long)page - 1) * count + index))) return false;
            return true;
        }, column, alias, transaction);
    }
    public IEnumerable<IReadOnlyDictionary<string, object?>> LazyById(DbConnection connection, int chunkSize = 1000,
        string? column = null, string? alias = null, DbTransaction? transaction = null) => LazyByKey(connection, chunkSize, column, alias, false, transaction);
    public IEnumerable<IReadOnlyDictionary<string, object?>> LazyByIdDesc(DbConnection connection, int chunkSize = 1000,
        string? column = null, string? alias = null, DbTransaction? transaction = null) => LazyByKey(connection, chunkSize, column, alias, true, transaction);
    private IEnumerable<IReadOnlyDictionary<string, object?>> LazyByKey(DbConnection connection, int size, string? column, string? alias, bool descending, DbTransaction? transaction)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size); EnsureKeyBatchSource(); column ??= "id"; alias ??= column; var skip = GetOffset();
        return KeyQueryBatching.Lazy(size, GetLimit(), (last, count, page) => ReadKeyBatch(connection, transaction, column, skip, last, count, page, descending), row => row.GetValueOrDefault(alias), alias);
    }
    private IReadOnlyList<IReadOnlyDictionary<string, object?>> ReadKeyBatch(DbConnection connection, DbTransaction? transaction, string column,
        long? skip, object? last, long size, int page, bool descending)
    {
        var query = Clone(); if (skip is not null and not 0 && page > 1) query.Offset(0);
        return size == 0 ? Array.Empty<IReadOnlyDictionary<string, object?>>() : query.PageByKey(size, last, column, descending).Get(connection, transaction: transaction);
    }
}
