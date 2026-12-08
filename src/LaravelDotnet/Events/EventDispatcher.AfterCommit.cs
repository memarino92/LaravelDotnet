using System.Transactions;

namespace LaravelDotnet.Events;

public sealed partial class EventDispatcher
{
    public Task<IReadOnlyList<object?>> DispatchAfterCommitAsync(object message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var transaction = Transaction.Current;
        if (transaction is null) return Task.FromResult(DispatchEvent(message));

        var completion = new TaskCompletionSource<IReadOnlyList<object?>>(TaskCreationOptions.RunContinuationsAsynchronously);
        transaction.TransactionCompleted += (_, args) =>
        {
            try
            {
                if (args.Transaction?.TransactionInformation.Status != TransactionStatus.Committed)
                {
                    completion.SetResult([]);
                    return;
                }
                using var scope = new TransactionScope(TransactionScopeOption.Suppress);
                var responses = DispatchEvent(message);
                scope.Complete();
                completion.SetResult(responses);
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        };
        return completion.Task;
    }
}
