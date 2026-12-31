using System.Transactions;

namespace LaravelDotnet.Queue;

public interface IQueueTransactions
{
    object? AddCallback(Func<object?> callback);
    void AddCallbackForRollback(Action callback);
}

/// <summary>Defers queue callbacks to an ambient .NET transaction and exposes their completion.</summary>
public sealed class QueueTransactions : IQueueTransactions
{
    private readonly object gate = new();
    private readonly List<Task> pending = [];
    public Task Completion { get { lock (gate) return Task.WhenAll(pending); } }
    public object? AddCallback(Func<object?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (Transaction.Current is not { } transaction) return callback();
        Register(transaction, () => callback(), TransactionStatus.Committed); return null;
    }
    public void AddCallbackForRollback(Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (Transaction.Current is { } transaction) Register(transaction, callback, TransactionStatus.Aborted);
    }
    private void Register(Transaction transaction, Action callback, TransactionStatus status)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate) pending.Add(completion.Task);
        transaction.TransactionCompleted += (_, args) =>
        {
            try
            {
                var result = args.Transaction?.TransactionInformation.Status;
                if (result == status || status == TransactionStatus.Aborted && result == TransactionStatus.InDoubt)
                { using var scope = new TransactionScope(TransactionScopeOption.Suppress); callback(); scope.Complete(); }
                completion.SetResult();
            }
            catch (Exception error) { completion.SetException(error); }
        };
    }
}
