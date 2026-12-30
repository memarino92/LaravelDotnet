using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    public bool Update(DbConnection connection, IReadOnlyDictionary<string, object?>? attributes = null,
        DbTransaction? transaction = null, bool touch = true)
    {
        if (!Exists) return false;
        Fill(attributes ?? new Dictionary<string, object?>());
        return Save(connection, transaction, touch);
    }
}
