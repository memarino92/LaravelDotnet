using System.Data.Common;
using System.Globalization;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    private sealed record TouchFrame(Model Model, DbConnection Connection, string? Key, TouchFrame? Parent);
    private static readonly AsyncLocal<TouchFrame?> touching = new();
    private static readonly AsyncLocal<TouchSuppression?> touchSuppression = new();
    private sealed record TouchSuppression(Type[] Types, TouchSuppression? Parent);
    private string[]? touchedRelations;

    protected virtual IReadOnlyCollection<string> TouchedRelations => [];

    protected virtual IModelRelation BuildRelationship(string name, DbConnection connection, DbTransaction? transaction) =>
        throw new InvalidOperationException($"Relationship [{name}] is not defined on [{GetType().Name}].");

    public IModelRelation Relationship(string name, DbConnection connection, DbTransaction? transaction = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(connection);
        var relation = BuildRelationship(name, connection, transaction);
        if (relation is INamedModelRelation named) named.SetRelationName(name);
        relation.EventDispatcher ??= EventDispatcher;
        return relation;
    }

    public object? GetRelated(string name, DbConnection connection, DbTransaction? transaction = null)
    {
        if (!RelationLoaded(name)) SetRelation(name, Relationship(name, connection, transaction).GetResults());
        return GetRelation(name);
    }

    public IReadOnlyCollection<string> GetTouchedRelations() => (touchedRelations ?? TouchedRelations.ToArray()).ToArray();
    public bool Touches(string name) => GetTouchedRelations().Contains(name, StringComparer.Ordinal);

    public Model SetTouchedRelations(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var snapshot = names.ToArray();
        Array.ForEach(snapshot, name => ArgumentException.ThrowIfNullOrEmpty(name));
        touchedRelations = snapshot;
        return this;
    }

    public void TouchOwners(DbConnection connection, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var key = GetKey() is { } value ? value is byte[] bytes ? Convert.ToHexString(bytes)
            : Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        var previous = touching.Value;
        for (var frame = previous; frame is not null; frame = frame.Parent)
            if (ReferenceEquals(frame.Model, this) || key is not null && frame.Key == key &&
                frame.Model.GetType() == GetType() && frame.Model.Table == Table && ReferenceEquals(frame.Connection, connection)) return;
        touching.Value = new(this, connection, key, previous);
        try
        {
            foreach (var name in GetTouchedRelations())
            {
                var relation = Relationship(name, connection, transaction);
                if (quietEventDepth > 0) relation.EventDispatcher = null;
                relation.Touch();
                if (!RelationLoaded(name)) SetRelation(name, relation.GetResults());
                if (GetRelation(name) is Model owner) TouchOwner(owner, true);
                else if (GetRelation(name) is IEnumerable<Model> owners)
                    foreach (var related in owners) TouchOwner(related, false);
            }
        }
        finally { touching.Value = previous; }

        void TouchOwner(Model owner, bool savedEvent)
        {
            owner.EventDispatcher ??= EventDispatcher;
            bool Touch()
            {
                if (savedEvent) owner.FireEvent("saved", false);
                owner.TouchOwners(connection, transaction);
                return true;
            }
            if (quietEventDepth > 0) owner.WithoutModelEvents(Touch);
            else Touch();
        }
    }

    public static bool IsIgnoringTouch<TModel>() where TModel : Model, new() => IsIgnoringTouch(new TModel());

    internal static bool IsIgnoringTouch(Model model)
    {
        if (!model.Timestamps || string.IsNullOrEmpty(model.UpdatedAtColumn)) return true;
        for (var frame = touchSuppression.Value; frame is not null; frame = frame.Parent)
            if (frame.Types.Any(type => type.IsAssignableFrom(model.GetType()))) return true;
        return false;
    }

    public static IDisposable WithoutTouching<TModel>() where TModel : Model => WithoutTouchingOn(typeof(TModel));

    public static IDisposable WithoutTouchingOn(params Type[] modelTypes)
    {
        ArgumentNullException.ThrowIfNull(modelTypes);
        var types = modelTypes.ToArray();
        foreach (var type in types)
            if (type is null || !typeof(Model).IsAssignableFrom(type))
                throw new ArgumentException("Touch scopes require model types.", nameof(modelTypes));
        return new TouchScope(types);
    }

    private sealed class TouchScope : IDisposable
    {
        private readonly TouchSuppression frame;
        private bool disposed;
        public TouchScope(Type[] types)
        {
            frame = new(types, touchSuppression.Value);
            touchSuppression.Value = frame;
        }
        public void Dispose()
        {
            if (disposed) return;
            if (!ReferenceEquals(touchSuppression.Value, frame))
                throw new InvalidOperationException("Touch scopes must be disposed in reverse order in the active context.");
            touchSuppression.Value = frame.Parent;
            disposed = true;
        }
    }
}
