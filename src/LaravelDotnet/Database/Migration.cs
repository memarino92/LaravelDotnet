using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed record Migration(string Name, Action<DbConnection, DbTransaction> Up,
    Action<DbConnection, DbTransaction> Down);
