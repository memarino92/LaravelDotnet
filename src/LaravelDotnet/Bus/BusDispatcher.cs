using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Pipeline;
using CommandPipeline = LaravelDotnet.Pipeline.Pipeline;
using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Bus;

/// <summary>Dispatches commands immediately or through an application queue connection.</summary>
public sealed partial class BusDispatcher(IServiceProvider services, Func<string?, IQueue?>? queueResolver = null, QueueRoutes? routes = null)
{
    private readonly ConcurrentDictionary<Type, Type> handlers = new();
    private Pipe<object?>[] pipes = [];
    public QueueRoutes Routes { get; } = routes ?? new();
    public PendingChain Chain(IEnumerable<object?>? jobs = null)
    { var prepared = Queueable.Prepare(jobs ?? []).ToArray(); return new PendingChain(services, prepared.FirstOrDefault(), prepared.Skip(1), this); }
    public object? DispatchChain(IEnumerable<object?> jobs) => Chain(jobs).Dispatch();
    public object? DispatchChain(params object?[] jobs) => Chain(jobs).Dispatch();
    public PendingDispatch Pending(Queueable command) => new(services, command);
    public PendingBatch Batch(IEnumerable<object?> jobs) => new(services, jobs);
    public BusDispatcher Map<TCommand, THandler>() where THandler : class => Map(typeof(TCommand), typeof(THandler));
    public BusDispatcher Map(Type command, Type handler)
    { ArgumentNullException.ThrowIfNull(command); ArgumentNullException.ThrowIfNull(handler); handlers[command] = handler; return this; }
    public BusDispatcher Map(IReadOnlyDictionary<Type, Type> mappings)
    { ArgumentNullException.ThrowIfNull(mappings); foreach (var (command, handler) in mappings) Map(command, handler); return this; }
    public bool HasCommandHandler(object command) => handlers.ContainsKey(command.GetType());
    public object? GetCommandHandler(object command) => handlers.TryGetValue(command.GetType(), out var handler) ? ActivatorUtilities.GetServiceOrCreateInstance(services, handler) : null;
    public BusDispatcher PipeThrough(params Pipe<object?>[] stages) { ArgumentNullException.ThrowIfNull(stages); pipes = stages.ToArray(); return this; }
    public bool CommandShouldBeQueued(object command) => command is IShouldQueue;
    public object? Dispatch(object command)
    { ArgumentNullException.ThrowIfNull(command); return queueResolver is not null && CommandShouldBeQueued(command) ? DispatchToQueue(command) : DispatchNow(command); }
    public object? DispatchSync(object command, object? handler = null) =>
        queueResolver is not null && command is IShouldQueue && command is Queueable options ? DispatchToQueue(options.OnConnection("sync")) : DispatchNow(command, handler);
    public object? DispatchNow(object command, object? handler = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        handler ??= GetCommandHandler(command);
        return CommandPipeline.Send<object?>(command, services).Through(pipes).Then(value => Invoke(handler ?? value!, handler is null ? null : value));
    }
    private object? Invoke(object target, object? command)
    {
        var method = target is Delegate callback ? callback.Method : target.GetType().GetMethod("Handle", BindingFlags.Instance | BindingFlags.Public) ?? target.GetType().GetMethod("Invoke", BindingFlags.Instance | BindingFlags.Public)
            ?? throw new InvalidOperationException($"{target.GetType().Name} has no public Handle or Invoke method.");
        var parameters = method.GetParameters();
        var arguments = new object?[parameters.Length];
        for (var index = 0; index < parameters.Length; index++)
        {
            var parameter = parameters[index];
            if (command is not null && index == 0) arguments[index] = command;
            else if (command is not null && parameter.HasDefaultValue) arguments[index] = parameter.DefaultValue;
            else if (command is not null) throw new InvalidOperationException("Mapped handlers accept the command and optional arguments only.");
            else if (parameter.ParameterType == typeof(IServiceProvider)) arguments[index] = services;
            else if (services.GetService(parameter.ParameterType) is { } dependency) arguments[index] = dependency;
            else if (parameter.HasDefaultValue) arguments[index] = parameter.DefaultValue;
            else arguments[index] = ActivatorUtilities.GetServiceOrCreateInstance(services, parameter.ParameterType);
        }
        try { return target is Delegate action ? action.DynamicInvoke(arguments) : method.Invoke(target, arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
    internal IQueue ResolveQueue(string? connection) => queueResolver?.Invoke(connection) ?? throw new InvalidOperationException("Queue resolver did not return a Queue implementation.");
    public object? DispatchToQueue(object command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var connection = QueueConfiguration.Connection(command) ?? Routes.GetConnection(command);
        var queue = ResolveQueue(connection);
        if (command is ICustomQueueable custom) return custom.Queue(queue, command);
        var name = QueueConfiguration.Queue(command) ?? Routes.GetQueue(command);
        return QueueConfiguration.Delay(command) is { } delay ? queue.Later(delay, command, name) : queue.Push(command, name);
    }
    public void Bulk(IEnumerable<object> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var groups = new Dictionary<string, Group>(StringComparer.Ordinal);
        foreach (var command in commands)
        {
            if (queueResolver is null || !CommandShouldBeQueued(command)) { DispatchNow(command); continue; }
            var connection = QueueConfiguration.Connection(command) ?? Routes.GetConnection(command);
            var queue = QueueConfiguration.Queue(command) ?? Routes.GetQueue(command);
            var key = connection + ":" + queue;
            if (!groups.TryGetValue(key, out var group)) groups[key] = group = new();
            group.Connection = connection; group.Queue = queue; group.Commands.Add(command);
        }
        foreach (var group in groups.Values) ResolveQueue(group.Connection).Bulk(group.Commands, group.Queue);
    }
    private sealed class Group { public string? Connection; public string? Queue; public List<object> Commands { get; } = []; }
}
