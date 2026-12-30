using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed class DatabaseTransactions(DbConnection connection)
{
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
                result = callback(transaction);
                transaction.Commit();
                committed = callbacks.ToArray();
            }
            finally
            {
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
        var savepoint = "transaction_" + Guid.NewGuid().ToString("N");
        var callbackCount = callbacks.Count;
        transaction.Save(savepoint);
        try
        {
            var result = callback(transaction);
            transaction.Release(savepoint);
            return result;
        }
        catch
        {
            transaction.Rollback(savepoint);
            transaction.Release(savepoint);
            callbacks.RemoveRange(callbackCount, callbacks.Count - callbackCount);
            throw;
        }
    }
}
