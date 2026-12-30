using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    public bool SaveOrIgnore(DbConnection connection, string uniqueBy, DbTransaction? transaction = null, bool touch = true) =>
        SaveOrIgnore(connection, transaction, [uniqueBy], touch);

    public bool SaveOrIgnore(DbConnection connection, DbTransaction? transaction = null, IEnumerable<string>? uniqueBy = null, bool touch = true)
    {
        if (Exists) throw new InvalidOperationException("Cannot use SaveOrIgnore on an existing model.");
        MergeCachedAccessors();
        if (!FireEvent("saving")) return false;
        if (UsesUniqueIds) SetUniqueIds();
        if (!FireEvent("creating")) return false;
        if (UsesTimestamps()) UpdateTimestamps();
        var values = GetAttributes();
        if (values.Count > 0)
        {
            var rows = new SqliteQueryBuilder(Table).InsertOrIgnoreReturning(connection, values,
                uniqueBy: uniqueBy, transaction: transaction);
            if (rows.Count == 0) return false;
            if (Incrementing) SetAttribute(KeyName, rows[0][KeyName]);
            Exists = true;
            WasRecentlyCreated = true;
            RefreshSavedAttributes(connection, transaction);
            FireEvent("created", false);
        }
        FinishSave(connection, transaction, touch);
        return true;
    }
}
