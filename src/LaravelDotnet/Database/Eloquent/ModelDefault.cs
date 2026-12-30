using LaravelDotnet.Events;

namespace LaravelDotnet.Database.Eloquent;

public sealed class ModelDefault<T> where T : Model, new()
{
    private readonly Func<T, Model, T?>? configure;
    private ModelDefault(Func<T, Model, T?>? configure = null) => this.configure = configure;
    public static ModelDefault<T> Empty { get; } = new();

    public static ModelDefault<T> WithAttributes(IReadOnlyDictionary<string, object?> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var values = attributes.ToDictionary();
        return new((model, _) => { model.ForceFill(values); return model; });
    }

    public static ModelDefault<T> Configure(Action<T, Model> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return new((model, parent) => { configure(model, parent); return model; });
    }

    public static ModelDefault<T> Factory(Func<T, Model, T?> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return new(factory);
    }

    internal T Create(Model parent, EventDispatcher? events, Action<T>? initialize = null)
    {
        var model = new T { EventDispatcher = events };
        initialize?.Invoke(model);
        return configure?.Invoke(model, parent) ?? model;
    }
}
