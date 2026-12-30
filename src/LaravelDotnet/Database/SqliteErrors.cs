using System.Data.Common;
using Microsoft.Data.Sqlite;

namespace LaravelDotnet.Database;

internal static class SqliteErrors
{
    // SQLITE_CONSTRAINT_PRIMARYKEY, SQLITE_CONSTRAINT_UNIQUE, SQLITE_CONSTRAINT_ROWID.
    internal static bool IsUniqueConstraintViolation(DbException error) =>
        error is SqliteException { SqliteExtendedErrorCode: 1555 or 2067 or 2579 };
}
