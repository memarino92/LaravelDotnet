using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Pipeline;

public delegate T Pipe<T>(T value, Func<T, T> next);

public interface IPipe<T>
{
    T Handle(T value, Func<T, T> next);
}

public static class Pipeline
{
    public static Pipeline<T> Send<T>(T value, IServiceProvider? services = null) => new(value, services);
}

/// <summary>A synchronous pipeline for one input. Pipes can transform or bypass the remaining chain.</summary>
public sealed class Pipeline<T>(T value, IServiceProvider? services = null)
{
    private readonly List<Pipe<T>> pipes = [];
    private Action<T>? onFinally;
    private bool transactional;
    private string? transactionName;

    public Pipeline<T> WithinTransaction(string? name = null)
    {
        transactional = true;
        transactionName = name;
        return this;
    }

    public Pipeline<T> WithoutTransaction()
    {
        transactional = false;
        return this;
    }

    public Pipeline<T> When(bool condition, Action<Pipeline<T>> configure, Action<Pipeline<T>>? otherwise = null)
    {
        ArgumentNullException.ThrowIfNull(configure);
        (condition ? configure : otherwise)?.Invoke(this);
        return this;
    }

    public Pipeline<T> Unless(bool condition, Action<Pipeline<T>> configure, Action<Pipeline<T>>? otherwise = null) =>
        When(!condition, configure, otherwise);

    public Pipeline<T> Through(params Pipe<T>[] stages)
    {
        ArgumentNullException.ThrowIfNull(stages);
        pipes.Clear();
        pipes.AddRange(stages);
        return this;
    }

    public Pipeline<T> Pipe(params Pipe<T>[] stages)
    {
        pipes.AddRange(stages);
        return this;
    }

    public Pipeline<T> Pipe<TPipe>() where TPipe : class, IPipe<T> =>
        Pipe<TPipe>(static (stage, input, next) => stage.Handle(input, next));

    public Pipeline<T> Pipe<TPipe>(Func<TPipe, T, Func<T, T>, T> invoke) where TPipe : class
    {
        ArgumentNullException.ThrowIfNull(invoke);
        return Pipe((input, next) =>
        {
            if (services is null) throw new InvalidOperationException("Resolving a pipeline stage requires a service provider.");
            return invoke(services.GetRequiredService<TPipe>(), input, next);
        });
    }

    public Pipeline<T> Finally(Action<T> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        onFinally = callback;
        return this;
    }

    public T Then(Func<T, T> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var chain = destination;
        for (var i = pipes.Count - 1; i >= 0; i--)
        {
            var stage = pipes[i];
            var next = chain;
            chain = input => stage(input, next);
        }
        try
        {
            if (!transactional) return chain(value);
            if (services is null) throw new InvalidOperationException("A transactional pipeline requires a service provider.");
            var transaction = transactionName is null ? services.GetRequiredService<IPipelineTransaction>() :
                services.GetRequiredKeyedService<IPipelineTransaction>(transactionName);
            return transaction.Run(() => chain(value));
        }
        finally { onFinally?.Invoke(value); }
    }

    public T ThenReturn() => Then(input => input);
}
