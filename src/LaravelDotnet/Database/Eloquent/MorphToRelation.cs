using System.Data.Common;
using System.Globalization;
using LaravelDotnet.Events;

namespace LaravelDotnet.Database.Eloquent;

public sealed class MorphToRelation : IModelRelation
{
    private readonly DbConnection connection;
    private readonly DbTransaction? transaction;
    private readonly MorphMap types;
    private readonly Dictionary<Type, Action<object>> constraints = [];
    private int? trashedMode;
    private bool defaultEnabled;
    private Action<Model, Model>? initializeDefault;
    private Func<Model, Model?>? defaultFactory;
    public Model Child { get; }
    public string RelationName { get; }
    public string MorphType { get; }
    public string ForeignKeyName { get; }
    public string? OwnerKeyName { get; }
    public EventDispatcher? EventDispatcher { get; set; }

    internal MorphToRelation(Model child, DbConnection connection, string name, MorphMap types,
        string? typeColumn, string? idColumn, string? ownerKey, DbTransaction? transaction)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(types);
        Child = child;
        this.connection = connection;
        this.transaction = transaction;
        this.types = types;
        RelationName = name;
        MorphType = typeColumn ?? name + "_type";
        ForeignKeyName = idColumn ?? name + "_id";
        OwnerKeyName = ownerKey;
        EventDispatcher = child.EventDispatcher;
    }

    public MorphToRelation Constrain<T>(Action<ModelQuery<T>> configure) where T : Model, new()
    {
        ArgumentNullException.ThrowIfNull(configure);
        constraints[typeof(T)] = query => configure((ModelQuery<T>)query);
        return this;
    }
    public MorphToRelation WithTrashed() { trashedMode = 1; return this; }
    public MorphToRelation OnlyTrashed() { trashedMode = 2; return this; }
    public MorphToRelation WithoutTrashed() { trashedMode = 0; return this; }
    public MorphToRelation WithDefault(bool enabled = true)
    { defaultEnabled = enabled; initializeDefault = null; defaultFactory = null; return this; }
    public MorphToRelation WithDefault(Action<Model, Model> configure)
    { ArgumentNullException.ThrowIfNull(configure); WithDefault(); initializeDefault = configure; return this; }
    public MorphToRelation WithDefault(IReadOnlyDictionary<string, object?> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var values = attributes.ToDictionary();
        return WithDefault((model, _) => model.ForceFill(values));
    }
    public MorphToRelation WithDefault<T>(ModelDefault<T> definition) where T : Model, new()
    {
        ArgumentNullException.ThrowIfNull(definition);
        WithDefault();
        defaultFactory = parent => definition.Create(parent, EventDispatcher);
        return this;
    }

    private static string? TypeName(object? value) => value is null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
    private static string? Key(object? value) => value is null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
    private Model? DefaultFor(Model parent, string? discriminator)
    {
        if (!defaultEnabled) return null;
        if (defaultFactory is not null) return defaultFactory(parent);
        var model = string.IsNullOrEmpty(discriminator) ? new EmptyMorphModel() : types.Resolve(discriminator).NewModel();
        model.EventDispatcher = EventDispatcher;
        initializeDefault?.Invoke(model, parent);
        return model;
    }

    public Model? GetResults()
    {
        var discriminator = TypeName(Child.GetAttribute(MorphType));
        var id = Child.GetAttribute(ForeignKeyName);
        if (string.IsNullOrEmpty(discriminator) || id is null) return DefaultFor(Child, discriminator);
        var registration = types.Resolve(discriminator);
        var ownerKey = OwnerKeyName ?? registration.OwnerKey;
        var owners = registration.Fetch(connection, transaction, [id], ownerKey, EventDispatcher, trashedMode,
            constraints.GetValueOrDefault(registration.ModelType), false);
        return owners.FirstOrDefault() ?? DefaultFor(Child, discriminator);
    }

    object? IModelRelation.GetResults() => GetResults();

    public int? Touch()
    {
        var discriminator = TypeName(Child.GetAttribute(MorphType));
        var id = Child.GetAttribute(ForeignKeyName);
        if (string.IsNullOrEmpty(discriminator) || id is null) return null;
        var registration = types.Resolve(discriminator);
        var model = registration.NewModel();
        if (Model.IsIgnoringTouch(model)) return null;
        var query = BuildOwnerQuery(registration, null, "r");
        query.ClearModelScopes();
        query.Where(OwnerKeyName ?? registration.OwnerKey, id);
        return query.Update(connection, new Dictionary<string, object?>
        {
            [model.UpdatedAtColumn!] = model.FreshTimestampString()
        }, transaction);
    }

    internal void Load(IReadOnlyList<Model> children, bool skipEagerLoads = false)
    {
        var entries = children.Select(child => (Child: child, Type: TypeName(child.GetAttribute(MorphType)),
            Id: child.GetAttribute(ForeignKeyName))).ToArray();
        foreach (var entry in entries) entry.Child.SetRelation(RelationName, DefaultFor(entry.Child, entry.Type));
        foreach (var group in entries.Where(entry => !string.IsNullOrEmpty(entry.Type) && entry.Id is not null)
            .GroupBy(entry => entry.Type!, StringComparer.Ordinal))
        {
            var registration = types.Resolve(group.Key);
            var ownerKey = OwnerKeyName ?? registration.OwnerKey;
            var owners = registration.Fetch(connection, transaction, group.Select(entry => entry.Id).Distinct(),
                ownerKey, EventDispatcher, trashedMode, constraints.GetValueOrDefault(registration.ModelType), skipEagerLoads);
            var lookup = owners.Where(owner => owner.GetAttribute(ownerKey) is not null)
                .ToLookup(owner => Key(owner.GetAttribute(ownerKey)), StringComparer.Ordinal);
            foreach (var entry in group)
                if (lookup[Key(entry.Id)].FirstOrDefault() is { } owner) entry.Child.SetRelation(RelationName, owner);
        }
    }

    internal SqliteQueryBuilder BuildOwnerQuery(MorphMap.Registration registration, string? alias, string path) =>
        registration.BuildQuery(connection, transaction, alias, path, EventDispatcher, trashedMode,
            constraints.GetValueOrDefault(registration.ModelType));

    internal void LoadNestedMissing(IReadOnlyList<Model> children)
    {
        var owners = children.Select(child => child.GetRelation(RelationName)).OfType<Model>()
            .Distinct<Model>(ReferenceEqualityComparer.Instance).ToArray();
        var registrations = types.Registrations();
        foreach (var group in owners.GroupBy(owner => owner.GetType()))
        {
            var registration = registrations.FirstOrDefault(entry => entry.ModelType == group.Key);
            registration?.LoadMissing(connection, transaction, group.ToArray(), EventDispatcher,
                constraints.GetValueOrDefault(group.Key));
        }
    }

    public Model Associate(Model? owner)
    {
        if (owner is null) return Dissociate();
        var registration = types.Resolve(owner);
        var key = OwnerKeyName ?? registration.OwnerKey;
        Child.SetAttribute(ForeignKeyName, owner.GetAttribute(key) ?? owner.GetKey());
        Child.SetAttribute(MorphType, registration.Discriminator);
        return Child.SetRelation(RelationName, owner);
    }

    public Model Dissociate()
    {
        Child.SetAttribute(ForeignKeyName, null);
        Child.SetAttribute(MorphType, null);
        return Child.SetRelation(RelationName, null);
    }

    private sealed class EmptyMorphModel : Model { public override bool Timestamps => false; }
}
