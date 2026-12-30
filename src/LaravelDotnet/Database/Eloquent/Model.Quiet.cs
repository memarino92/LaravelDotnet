using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    public bool SaveQuietly(DbConnection connection, DbTransaction? transaction = null, bool touch = true) =>
        WithoutModelEvents(() => Save(connection, transaction, touch));

    public bool UpdateQuietly(DbConnection connection, IReadOnlyDictionary<string, object?>? attributes = null,
        DbTransaction? transaction = null, bool touch = true)
    {
        if (!Exists) return false;
        Fill(attributes ?? new Dictionary<string, object?>());
        return SaveQuietly(connection, transaction, touch);
    }

    public bool DeleteQuietly(DbConnection connection, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => Delete(connection, transaction));

    public bool RestoreQuietly(DbConnection connection, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => Restore(connection, transaction));

    public bool ForceDeleteQuietly(DbConnection connection, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => ForceDelete(connection, transaction));

    public Model ReplicateQuietly(IEnumerable<string>? except = null) =>
        WithoutModelEvents(() => ReplicateCore(except, quiet: true));
}
