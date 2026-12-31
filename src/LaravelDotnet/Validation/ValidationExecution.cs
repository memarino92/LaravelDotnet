namespace LaravelDotnet.Validation;

internal static class ValidationExecution
{
    internal static T CompleteSynchronously<T>(ValueTask<T> operation)
    {
        if (!operation.IsCompleted) throw new InvalidOperationException("Validation requires an asynchronous API.");
        return operation.GetAwaiter().GetResult();
    }
    internal static void CompleteSynchronously(ValueTask operation)
    {
        if (!operation.IsCompleted) throw new InvalidOperationException("Validation requires an asynchronous API.");
        operation.GetAwaiter().GetResult();
    }
}
