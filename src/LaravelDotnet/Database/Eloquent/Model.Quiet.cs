using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    public bool SaveQuietly(DbConnection connection, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => Save(connection, transaction));
}
