using System.Data.Common;
using System.Runtime.CompilerServices;

namespace LaravelDotnet.Database;

public sealed class DatabaseTransactions(DbConnection connection)
{
    private static readonly ConditionalWeakTable<DbConnection, DatabaseTransactions> activeConnections = new();
    private static readonly ConditionalWeakTable<DbTransaction, DatabaseTransactions> activeTransactions = new();
    private readonly Lock gate = new();
    private readonly List<Action> callbacks = [];
    private DbTransaction? current;

    public void AfterCommit(Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        lock (gate)
        {
            if (current is null) throw new InvalidOperationException("There is no active transaction.");
            callbacks.Add(callback);
        }
    }

    public T Transaction<T>(Func<DbTransaction, T> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        T result;
        Action[] committed;
        lock (gate)
        {
            if (current is not null) return Nested(callback);
            using var transaction = connection.BeginTransaction();
            current = transaction;
            try
            {
                activeConnections.Add(connection, this);
                activeTransactions.Add(transaction, this);
                result = callback(transaction);
                transaction.Commit();
                committed = callbacks.ToArray();
            }
            finally
            {
                if (activeTransactions.TryGetValue(transaction, out var transactionOwner) && ReferenceEquals(transactionOwner, this))
                    activeTransactions.Remove(transaction);
                if (activeConnections.TryGetValue(connection, out var connectionOwner) && ReferenceEquals(connectionOwner, this))
                    activeConnections.Remove(connection);
                current = null;
                callbacks.Clear();
            }
        }
        foreach (var action in committed) action();
        return result;
    }

    private T Nested<T>(Func<DbTransaction, T> callback)
    {
        var transaction = current!;
        var callbackCount = callbacks.Count;
        try
        {
            return RunSavepoint(transaction, () => callback(transaction));
        }
        catch
        {
            callbacks.RemoveRange(callbackCount, callbacks.Count - callbackCount);
            throw;
        }
    }

    internal static TResult Execute<TResult>(DbConnection connection, DbTransaction? transaction, Func<DbTransaction, TResult> action)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(action);
        if (transaction is not null) return WithSavepoint(transaction, () => action(transaction));
        if (activeConnections.TryGetValue(connection, out var owner)) return owner.Transaction(action);
        return new DatabaseTransactions(connection).Transaction(action);
    }

    internal static TResult WithSavepoint<TResult>(DbTransaction? transaction, Func<TResult> action)
    {
        if (transaction is null) return action();
        if (activeTransactions.TryGetValue(transaction, out var owner))
            lock (owner.gate)
                if (ReferenceEquals(owner.current, transaction)) return owner.Nested(_ => action());
        return RunSavepoint(transaction, action);
    }

    private static TResult RunSavepoint<TResult>(DbTransaction transaction, Func<TResult> action)
    {
        if (!transaction.SupportsSavepoints) return action();
        var savepoint = "transaction_" + Guid.NewGuid().ToString("N");
        transaction.Save(savepoint);
        try
        {
            var result = action();
            transaction.Release(savepoint);
            return result;
        }
        catch
        {
            transaction.Rollback(savepoint);
            transaction.Release(savepoint);
            throw;
        }
    }
}
