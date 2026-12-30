using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    private sealed record TimestampFrame(Type[] Models, TimestampFrame? Parent);
    private static readonly AsyncLocal<TimestampFrame?> timestampScopes = new();

    public virtual bool UsesTimestamps() => Timestamps && !IsIgnoringTimestamps(GetType());

    public static bool IsIgnoringTimestamps<TModel>() where TModel : Model => IsIgnoringTimestamps(typeof(TModel));

    public static bool IsIgnoringTimestamps(Type modelType)
    {
        ArgumentNullException.ThrowIfNull(modelType);
        for (var frame = timestampScopes.Value; frame is not null; frame = frame.Parent)
            if (frame.Models.Any(type => type.IsAssignableFrom(modelType))) return true;
        return false;
    }

    public static IDisposable WithoutTimestamps<TModel>() where TModel : Model => WithoutTimestampsOn(typeof(TModel));

    public static IDisposable WithoutTimestampsOn(params Type[] modelTypes)
    {
        ArgumentNullException.ThrowIfNull(modelTypes);
        var types = modelTypes.ToArray();
        foreach (var type in types)
            if (type is null || !typeof(Model).IsAssignableFrom(type))
                throw new ArgumentException("Timestamp scopes require model types.", nameof(modelTypes));
        return new TimestampScope(types);
    }

    public bool Touch(DbConnection connection, string? attribute = null, DbTransaction? transaction = null)
    {
        if (!string.IsNullOrEmpty(attribute)) return TouchAttributes(connection, [attribute], transaction);
        if (!UsesTimestamps()) return false;
        UpdateTimestamps();
        return Save(connection, transaction);
    }

    public bool Touch(DbConnection connection, IEnumerable<string> attributes, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var names = attributes.ToArray();
        Array.ForEach(names, name => ArgumentException.ThrowIfNullOrEmpty(name));
        return names.Length == 0 ? Touch(connection, transaction: transaction) : TouchAttributes(connection, names, transaction);
    }

    public bool TouchQuietly(DbConnection connection, string? attribute = null, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => Touch(connection, attribute, transaction));

    public bool TouchQuietly(DbConnection connection, IEnumerable<string> attributes, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => Touch(connection, attributes, transaction));

    private bool TouchAttributes(DbConnection connection, IEnumerable<string> attributes, DbTransaction? transaction)
    {
        var timestamp = FreshTimestampString();
        foreach (var name in attributes) SetAttribute(name, timestamp);
        return Save(connection, transaction);
    }

    private sealed class TimestampScope : IDisposable
    {
        private readonly TimestampFrame frame;
        private bool disposed;

        public TimestampScope(Type[] models)
        {
            frame = new(models, timestampScopes.Value);
            timestampScopes.Value = frame;
        }

        public void Dispose()
        {
            if (disposed) return;
            if (!ReferenceEquals(timestampScopes.Value, frame))
                throw new InvalidOperationException("Timestamp scopes must be disposed in reverse order in the active context.");
            timestampScopes.Value = frame.Parent;
            disposed = true;
        }
    }
}
