using System.ComponentModel;
using System.Reflection;

namespace LaravelDotnet.Queue;

internal static class QueueConfiguration
{
    internal static string? Connection(object command) => QueueOption.Optional(Read<ConnectionAttribute>(command, "Connection", attribute => attribute.Connection));
    internal static string? Queue(object command) => QueueOption.Optional(Read<QueueAttribute>(command, "Queue", attribute => attribute.Queue));
    internal static object? DeleteWhenMissingModels(object command) => Read<DeleteWhenMissingModelsAttribute>(command, "DeleteWhenMissingModels", _ => true);
    internal static object? Delay(object command) => Read<DelayAttribute>(command, "Delay", attribute => attribute.Seconds);
    internal static object? UniqueFor(object command) => Read<UniqueForAttribute>(command, "UniqueFor", attribute => attribute.Seconds);
    internal static object? DebounceFor(object command) => Read<DebounceForAttribute>(command, "DebounceFor", attribute => attribute.Seconds);
    private static object? Read<T>(object command, string name, Func<T, object?> value) where T : Attribute
    {
        var type = command.GetType();
        MemberInfo? member = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public) ?? (MemberInfo?)type.GetField(name, BindingFlags.Instance | BindingFlags.Public);
        var current = member switch { PropertyInfo property => property.GetValue(command), FieldInfo field => field.GetValue(command), _ => null };
        var defaultValue = member?.GetCustomAttribute<DefaultValueAttribute>();
        if (current is not null && (command is Queueable options && options.Overrides(name) || defaultValue is not null && !Equals(current, defaultValue.Value))) return current;
        for (var owner = type; owner is not null; owner = owner.BaseType)
        {
            if (owner.GetCustomAttribute<T>(inherit: false) is not { } attribute) continue;
            return current is not null && member?.DeclaringType?.IsSubclassOf(owner) == true ? current : value(attribute);
        }
        return current;
    }
}
