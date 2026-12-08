using System.Transactions;

namespace LaravelDotnet.Pipeline;

public interface IPipelineTransaction
{
    T Run<T>(Func<T> operation);
}

public sealed class AmbientPipelineTransaction : IPipelineTransaction
{
    public T Run<T>(Func<T> operation)
    {
        using var scope = new TransactionScope(TransactionScopeOption.Required);
        var result = operation();
        scope.Complete();
        return result;
    }
}
