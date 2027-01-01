using Microsoft.Extensions.DependencyInjection;
using LaravelDotnet.Queue;

namespace LaravelDotnet.Events;

public interface IEventSubscriber
{
    void Subscribe(EventDispatcher events);
}

public interface IEventListener<in TEvent>
{
    object? Handle(TEvent message);
}

public sealed partial class EventDispatcher
{
    public void Subscribe(IEventSubscriber subscriber) => subscriber.Subscribe(this);

    public void Subscribe<TSubscriber>() where TSubscriber : class, IEventSubscriber =>
        Subscribe(Resolve<TSubscriber>());

    public void Subscribe(IReadOnlyDictionary<string, IReadOnlyList<Func<EventContext, object?>>> mappings)
    {
        foreach (var (name, listeners) in mappings)
            foreach (var listener in listeners)
                Listen(name, listener);
    }

    public void Listen<TListener>(string name) where TListener : class, IEventListener<EventContext>
    {
        if (typeof(IShouldQueue).IsAssignableFrom(typeof(TListener))) Listen(name, message => QueueListener<EventContext, TListener>(message));
        else Listen<TListener>(name, static (listener, message) => listener.Handle(message));
    }

    public void Listen<TListener>(string name, Func<TListener, EventContext, object?> invoke) where TListener : class
    {
        ArgumentNullException.ThrowIfNull(invoke);
        Listen(name, message => invoke(Resolve<TListener>(), message));
    }

    public void Listen<TEvent, TListener>() where TEvent : class where TListener : class, IEventListener<TEvent>
    {
        if (typeof(IShouldQueue).IsAssignableFrom(typeof(TListener))) Listen<TEvent>(message => QueueListener<TEvent, TListener>(message));
        else Listen<TEvent, TListener>(static (listener, message) => listener.Handle(message));
    }

    public void Listen<TEvent, TListener>(Func<TListener, TEvent, object?> invoke) where TEvent : class where TListener : class
    {
        ArgumentNullException.ThrowIfNull(invoke);
        Listen<TEvent>(message => invoke(Resolve<TListener>(), message));
    }

    private T Resolve<T>() where T : class =>
        (services ?? throw new InvalidOperationException("A service provider is required for listener resolution."))
            .GetRequiredService<T>();
}

public static class EventServiceExtensions
{
    /// <summary>Creates a dispatcher per dependency injection scope, resolving listeners when called.</summary>
    public static IServiceCollection AddLaravelEvents(this IServiceCollection services, Action<EventDispatcher> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return services.AddScoped(provider =>
        {
            var events = new EventDispatcher(provider);
            configure(events);
            return events;
        });
    }
}
