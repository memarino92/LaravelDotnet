using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    public bool SaveOrFail(DbConnection connection, DbTransaction? transaction = null) =>
        DatabaseTransactions.Execute(connection, transaction, active => Save(connection, active));

    public bool UpdateOrFail(DbConnection connection, IReadOnlyDictionary<string, object?>? attributes = null,
        DbTransaction? transaction = null)
    {
        if (!Exists) return false;
        Fill(attributes ?? new Dictionary<string, object?>());
        return SaveOrFail(connection, transaction);
    }

    public bool DeleteOrFail(DbConnection connection, DbTransaction? transaction = null)
    {
        if (!Exists) return false;
        return DatabaseTransactions.Execute(connection, transaction, active => Delete(connection, active));
    }
}
