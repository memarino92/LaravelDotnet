using System.Data.Common;
using System.Runtime.CompilerServices;

namespace LaravelDotnet.Database;

/// <summary>Modification state associated with an application-owned ADO.NET connection.</summary>
public static class DatabaseConnectionState
{
    private sealed class State { public int Modified; }
    private static readonly ConditionalWeakTable<DbConnection, State> States = new();
    private static State For(DbConnection connection) { ArgumentNullException.ThrowIfNull(connection); return States.GetValue(connection, static _ => new()); }
    public static bool HasModifiedRecords(this DbConnection connection) => Volatile.Read(ref For(connection).Modified) != 0;
    public static void RecordsHaveBeenModified(this DbConnection connection, bool value = true)
    { var state = For(connection); if (value) Volatile.Write(ref state.Modified, 1); }
    public static void ForgetRecordModificationState(this DbConnection connection) => Volatile.Write(ref For(connection).Modified, 0);
}

/// <summary>A scope's connection inventory; registration does not transfer connection ownership.</summary>
public sealed class DatabaseConnectionRegistry
{
    private readonly Lock gate = new();
    private readonly HashSet<DbConnection> connections = new(ReferenceEqualityComparer.Instance);
    public void Register(DbConnection connection) { ArgumentNullException.ThrowIfNull(connection); lock (gate) connections.Add(connection); }
    public void ForgetRecordModificationState() { lock (gate) foreach (var connection in connections) connection.ForgetRecordModificationState(); }
}
