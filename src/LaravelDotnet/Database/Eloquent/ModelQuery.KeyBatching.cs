namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public bool ChunkById(int count, Func<IReadOnlyList<T>, int, bool> callback, string? column = null, string? alias = null) =>
        OrderedChunkById(count, callback, column, alias);
    public bool ChunkByIdDesc(int count, Func<IReadOnlyList<T>, int, bool> callback, string? column = null, string? alias = null) =>
        OrderedChunkById(count, callback, column, alias, descending: true);
    public bool OrderedChunkById(int count, Func<IReadOnlyList<T>, int, bool> callback, string? column = null, string? alias = null, bool descending = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count); ArgumentNullException.ThrowIfNull(callback);
        QueryBuilder.EnsureKeyBatchSource();
        column ??= new T().KeyName; alias ??= column; var skip = QueryBuilder.GetOffset();
        return KeyQueryBatching.Chunk(count, QueryBuilder.GetLimit(), (last, size, page) => ReadKeyBatch(column, skip, last, size, page, descending),
            model => model.GetRawOriginal(alias), alias, callback);
    }
    public bool EachById(Func<T, long, bool> callback, int count = 1000, string? column = null, string? alias = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return ChunkById(count, (items, page) =>
        {
            for (var index = 0; index < items.Count; index++) if (!callback(items[index], checked(((long)page - 1) * count + index))) return false;
            return true;
        }, column, alias);
    }
    public IEnumerable<T> LazyById(int chunkSize = 1000, string? column = null, string? alias = null) => LazyByKey(chunkSize, column, alias, false);
    public IEnumerable<T> LazyByIdDesc(int chunkSize = 1000, string? column = null, string? alias = null) => LazyByKey(chunkSize, column, alias, true);
    private IEnumerable<T> LazyByKey(int size, string? column, string? alias, bool descending)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size); QueryBuilder.EnsureKeyBatchSource(); column ??= new T().KeyName; alias ??= column; var skip = QueryBuilder.GetOffset();
        return KeyQueryBatching.Lazy(size, QueryBuilder.GetLimit(), (last, count, page) => ReadKeyBatch(column, skip, last, count, page, descending), model => model.GetRawOriginal(alias), alias);
    }
    private IReadOnlyList<T> ReadKeyBatch(string column, long? skip, object? last, long size, int page, bool descending)
    {
        var query = Clone(); if (skip is not null and not 0 && page > 1) query.Offset(0);
        if (size == 0) return Array.Empty<T>();
        query.QueryBuilder.PageByKey(size, last, column, descending);
        return query.Get();
    }
}
