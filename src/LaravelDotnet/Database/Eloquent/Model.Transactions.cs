using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    public bool SaveOrFail(DbConnection connection, DbTransaction? transaction = null, bool touch = true) =>
        DatabaseTransactions.Execute(connection, transaction, active => Save(connection, active, touch));

    public bool UpdateOrFail(DbConnection connection, IReadOnlyDictionary<string, object?>? attributes = null,
        DbTransaction? transaction = null, bool touch = true)
    {
        if (!Exists) return false;
        Fill(attributes ?? new Dictionary<string, object?>());
        return SaveOrFail(connection, transaction, touch);
    }

    public bool DeleteOrFail(DbConnection connection, DbTransaction? transaction = null)
    {
        if (!Exists) return false;
        return DatabaseTransactions.Execute(connection, transaction, active => Delete(connection, active));
    }
}
