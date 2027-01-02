using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Data.Common;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model : LaravelDotnet.Routing.IUrlRoutable, IReadOnlyDictionary<string, object?>
{
    public virtual int PerPage => 15;
    public IEnumerable<string> Keys => ToDictionary().Keys;
    public IEnumerable<object?> Values => ToDictionary().Values;
    public int Count => ToDictionary().Count;
    public bool ContainsKey(string key) => ToDictionary().ContainsKey(key);
    public bool TryGetValue(string key, out object? value) => ToDictionary().TryGetValue(key, out value);
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => ToDictionary().GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    public virtual string RouteKeyName => KeyName;
    public object? GetRouteKey(string? bindingField = null) => GetAttribute(bindingField ?? RouteKeyName);
    private Dictionary<string, object?> accessorCache = new(StringComparer.Ordinal);
    private bool mergingAccessors;

    private void MergeCachedAccessors()
    {
        if (mergingAccessors) return;
        mergingAccessors = true;
        try
        {
            foreach (var (key, value) in accessorCache.ToArray())
                if (AttributeAccessors.TryGetValue(key, out var accessor) && accessor.Set is not null)
                    StoreAccessorResult(key, accessor.Set(value));
        }
        finally { mergingAccessors = false; }
    }

    private void StoreAccessorResult(string key, object? result)
    {
        if (result is IReadOnlyDictionary<string, object?> mapped)
        {
            foreach (var (name, item) in mapped) attributes[name] = item;
        }
        else attributes[key] = result;
    }
    private Dictionary<string, object?> relations = new(StringComparer.Ordinal);

    public Model SetRelation(string name, object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        relations[name] = value;
        return this;
    }

    public bool RelationLoaded(string name) => relations.ContainsKey(name);
    public object? GetRelation(string name) => relations.TryGetValue(name, out var value)
        ? value : throw new KeyNotFoundException($"Relation [{name}] is not loaded.");
    public Model UnsetRelation(string name) { relations.Remove(name); return this; }
    public IReadOnlyDictionary<string, object?> GetRelations() => Snapshot(relations);

    public Model Replicate(IEnumerable<string>? except = null) => ReplicateCore(except, quiet: false);

    private Model ReplicateCore(IEnumerable<string>? except, bool quiet)
    {
        var excluded = new HashSet<string>(except ?? [], StringComparer.Ordinal) { KeyName };
        excluded.UnionWith(UniqueIds);
        excluded.UnionWith(Refreshes);
        excluded.Add("laravel_through_key");
        if (CreatedAtColumn is { } created) excluded.Add(created);
        if (UpdatedAtColumn is { } updated) excluded.Add(updated);
        var values = GetAttributes().Where(pair => !excluded.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var copy = (Model)(Activator.CreateInstance(GetType()) ??
            throw new InvalidOperationException("Models require a parameterless constructor."));
        copy.SetRawAttributes(values);
        foreach (var relation in relations) copy.SetRelation(relation.Key, relation.Value);
        copy.EventDispatcher = EventDispatcher;
        if (!quiet) copy.FireEvent("replicating", false);
        return copy;
    }
    public virtual string Table => LaravelDotnet.Support.Str.Plural(
        Regex.Replace(Regex.Replace(GetType().Name, "([A-Z]+)([A-Z][a-z])", "$1_$2"), "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
    public virtual string KeyName => "id";
    public virtual string KeyType => "int";
    public virtual string MorphClass => GetType().FullName ?? GetType().Name;
    public virtual bool Incrementing => true;
    public virtual bool UsesSoftDeletes => false;
    public virtual string DeletedAtColumn => "deleted_at";
    private bool forceDeleting;
    public bool Trashed() => GetAttribute(DeletedAtColumn) is not null;
    public bool IsForceDeleting() => forceDeleting;

    public bool Restore(DbConnection connection, DbTransaction? transaction = null)
    {
        if (!UsesSoftDeletes) throw new InvalidOperationException("This model does not use soft deletes.");
        if (!FireEvent("restoring")) return false;
        SetAttribute(DeletedAtColumn, null);
        var saved = Save(connection, transaction);
        if (saved) FireEvent("restored", false);
        return saved;
    }

    public bool ForceDelete(DbConnection connection, DbTransaction? transaction = null)
    {
        if (!FireEvent("forceDeleting")) return false;
        forceDeleting = true;
        bool deleted;
        try
        {
            deleted = Delete(connection, transaction);
        }
        finally { forceDeleting = false; }
        if (deleted) FireEvent("forceDeleted", false);
        return deleted;
    }
    public virtual bool Timestamps => true;
    public virtual string? CreatedAtColumn => "created_at";
    public virtual string? UpdatedAtColumn => "updated_at";
    protected virtual DateTimeOffset FreshTimestamp() => DateTimeOffset.UtcNow;
    internal string FreshTimestampString() => FreshTimestamp().ToString(DateFormat, CultureInfo.InvariantCulture);
    internal string TouchTimestampString() => FreshTimestamp().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    public Model UpdateTimestamps()
    {
        var timestamp = FreshTimestampString();
        if (UpdatedAtColumn is { } updated && !IsDirty(updated)) SetAttribute(updated, timestamp);
        if (!Exists && CreatedAtColumn is { } created && !IsDirty(created)) SetAttribute(created, timestamp);
        return this;
    }
    public bool Exists { get; private set; }
    public bool WasRecentlyCreated { get; private set; }
    public LaravelDotnet.Events.EventDispatcher? EventDispatcher { get; set; }

    private bool FireEvent(string name, bool halt = true)
    {
        if (quietEventDepth > 0) return true;
        var eventName = "eloquent." + name + ": " + GetType().FullName;
        if (halt) return EventDispatcher?.Until(eventName, this) is not false;
        EventDispatcher?.Dispatch(eventName, this);
        return true;
    }
    public object? GetKey() => GetAttribute(KeyName);
    public virtual string GetForeignKey() => SnakeName(GetType().Name) + "_" + KeyName;

    public BelongsToManyRelation<T> BelongsToMany<T>(DbConnection connection, string? table = null,
        string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, DbTransaction? transaction = null) where T : Model, new()
        => BelongsToManyRelation<T>.CreateRelation(this, connection, table, foreignPivotKey, relatedPivotKey,
            parentKey, relatedKey, transaction);

    public MorphToManyRelation<T> MorphToMany<T>(DbConnection connection, string name, string? table = null,
        string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string? typeColumn = null, DbTransaction? transaction = null) where T : Model, new() =>
        MorphToManyRelation<T>.CreateMorphRelation(this, connection, name, table, foreignPivotKey, relatedPivotKey,
            parentKey, relatedKey, typeColumn, false, transaction);

    public MorphToManyRelation<T> MorphedByMany<T>(DbConnection connection, string name, string? table = null,
        string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string? typeColumn = null, DbTransaction? transaction = null) where T : Model, new() =>
        MorphToManyRelation<T>.CreateMorphRelation(this, connection, name, table, foreignPivotKey, relatedPivotKey,
            parentKey, relatedKey, typeColumn, true, transaction);

    public HasManyRelation<T> HasMany<T>(DbConnection connection, string? foreignKey = null, string? localKey = null,
        DbTransaction? transaction = null) where T : Model, new()
    {
        localKey ??= KeyName;
        foreignKey ??= SnakeName(GetType().Name) + "_" + KeyName;
        return new(this, connection, foreignKey, localKey, transaction)
            { EventDispatcher = EventDispatcher };
    }

    public HasOneRelation<T> HasOne<T>(DbConnection connection, string? foreignKey = null, string? localKey = null,
        DbTransaction? transaction = null) where T : Model, new()
    {
        localKey ??= KeyName;
        foreignKey ??= GetForeignKey();
        return new(this, connection, foreignKey, localKey, transaction)
            { EventDispatcher = EventDispatcher };
    }

    public HasManyThroughRelation<T, TThrough> HasManyThrough<T, TThrough>(DbConnection connection,
        string? firstKey = null, string? secondKey = null, string? localKey = null, string? secondLocalKey = null,
        DbTransaction? transaction = null) where T : Model, new() where TThrough : Model, new() =>
        new(this, connection, firstKey, secondKey, localKey, secondLocalKey, transaction);

    public HasOneThroughRelation<T, TThrough> HasOneThrough<T, TThrough>(DbConnection connection,
        string? firstKey = null, string? secondKey = null, string? localKey = null, string? secondLocalKey = null,
        DbTransaction? transaction = null) where T : Model, new() where TThrough : Model, new() =>
        new(this, connection, firstKey, secondKey, localKey, secondLocalKey, transaction);

    public MorphManyRelation<T> MorphMany<T>(DbConnection connection, string name, string? typeColumn = null,
        string? idColumn = null, string? localKey = null, DbTransaction? transaction = null) where T : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return new(this, connection, typeColumn ?? name + "_type", idColumn ?? name + "_id", localKey ?? KeyName, transaction)
            { EventDispatcher = EventDispatcher };
    }

    public MorphOneRelation<T> MorphOne<T>(DbConnection connection, string name, string? typeColumn = null,
        string? idColumn = null, string? localKey = null, DbTransaction? transaction = null) where T : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return new(this, connection, typeColumn ?? name + "_type", idColumn ?? name + "_id", localKey ?? KeyName, transaction)
            { EventDispatcher = EventDispatcher };
    }

    public MorphToRelation MorphTo(DbConnection connection, string name, MorphMap types, string? typeColumn = null,
        string? idColumn = null, string? ownerKey = null, DbTransaction? transaction = null) =>
        new(this, connection, name, types, typeColumn, idColumn, ownerKey, transaction);

    public BelongsToRelation<T> BelongsTo<T>(DbConnection connection, string? foreignKey = null, string? ownerKey = null,
        DbTransaction? transaction = null, string? relationName = null) where T : Model, new()
    {
        var related = new T();
        relationName ??= SnakeName(typeof(T).Name);
        ownerKey ??= related.KeyName;
        foreignKey ??= relationName + "_" + ownerKey;
        return new(this, connection, foreignKey, ownerKey, relationName, transaction)
            { EventDispatcher = EventDispatcher };
    }

    internal static string SnakeName(string name) =>
        Regex.Replace(Regex.Replace(name, "([A-Z]+)([A-Z][a-z])", "$1_$2"), "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant();

    public static ModelQuery<T> Query<T>(DbConnection connection, DbTransaction? transaction = null) where T : Model, new() =>
        new(connection, transaction);

    public static T Hydrate<T>(IReadOnlyDictionary<string, object?> values,
        LaravelDotnet.Events.EventDispatcher? events = null, IReadOnlyDictionary<string, string>? casts = null) where T : Model, new()
    {
        var model = Create<T>();
        if (casts is not null) model.MergeCasts(casts);
        model.SetRawAttributes(values, sync: true);
        model.Exists = true;
        model.EventDispatcher = events;
        model.FireEvent("retrieved", false);
        return model;
    }

    public static T? Find<T>(DbConnection connection, object id, DbTransaction? transaction = null) where T : Model, new()
    {
        return Query<T>(connection, transaction).Find(id);
    }

    public bool Save(DbConnection connection, DbTransaction? transaction = null, bool touch = true)
    {
        if (!FireEvent("saving")) return false;
        var query = new SqliteQueryBuilder(Table);
        if (!Exists)
        {
            if (UsesUniqueIds) SetUniqueIds();
            if (!FireEvent("creating")) return false;
            if (UsesTimestamps()) UpdateTimestamps();
            if (Incrementing && GetKey() is null)
                SetAttribute(KeyName, query.InsertGetId(connection, GetAttributes(), transaction: transaction));
            else query.Insert(connection, GetAttributes(), transaction);
            Exists = true;
            WasRecentlyCreated = true;
            RefreshSavedAttributes(connection, transaction);
            FireEvent("created", false);
        }
        else
        {
            if (IsDirty())
            {
                if (!FireEvent("updating")) return false;
                if (UsesTimestamps()) UpdateTimestamps();
                var dirty = GetDirty();
                if (dirty.Count > 0)
                {
                    SetKeysForSaveQuery(query).Update(connection, dirty, transaction);
                    RefreshSavedAttributes(connection, transaction);
                    SyncChanges();
                    FireEvent("updated", false);
                }
            }
        }
        FinishSave(connection, transaction, touch);
        return true;
    }

    private void FinishSave(DbConnection connection, DbTransaction? transaction, bool touch)
    {
        FireEvent("saved", false);
        if (touch && IsDirty()) TouchOwners(connection, transaction);
        SyncOriginal();
    }

    public Model? Fresh(DbConnection connection, DbTransaction? transaction = null)
    {
        if (!Exists) return null;
        var row = SetKeysForSaveQuery(new SqliteQueryBuilder(Table)).First(connection, transaction: transaction);
        if (row is null) return null;
        var model = NewInstanceForHydration();
        model.MergeCasts(runtimeCasts);
        model.SetRawAttributes(row, sync: true);
        model.Exists = true;
        model.EventDispatcher = EventDispatcher;
        model.FireEvent("retrieved", false);
        return model;
    }

    public Model Refresh(DbConnection connection, DbTransaction? transaction = null)
    {
        if (!Exists) return this;
        var fresh = Fresh(connection, transaction) ?? throw new ModelNotFoundException(GetType(), [GetKey()]);
        SetRawAttributes(fresh.GetAttributes(), sync: true);
        return this;
    }

    public bool Delete(DbConnection connection, DbTransaction? transaction = null)
    {
        if (!Exists) return false;
        if (!FireEvent("deleting")) return false;
        TouchOwners(connection, transaction);
        var query = SetKeysForSaveQuery(new SqliteQueryBuilder(Table));
        if (UsesSoftDeletes && !forceDeleting)
        {
            var timestamp = FreshTimestamp().ToString(DateFormat, CultureInfo.InvariantCulture);
            var values = new Dictionary<string, object?> { [DeletedAtColumn] = timestamp };
            if (UsesTimestamps() && UpdatedAtColumn is { } updated) values[updated] = timestamp;
            query.Update(connection, values, transaction);
            foreach (var (name, value) in values) { SetAttribute(name, value); original[name] = attributes[name]; }
            FireEvent("trashed", false);
        }
        else
        {
            query.Delete(connection, transaction: transaction);
            Exists = false;
        }
        FireEvent("deleted", false);
        return true;
    }

    protected virtual SqliteQueryBuilder SetKeysForSaveQuery(SqliteQueryBuilder query)
    {
        var key = original.TryGetValue(KeyName, out var previous) ? previous : GetKey();
        if (key is null) throw new InvalidOperationException("Persisting a model requires its primary key.");
        return query.Where(KeyName, key);
    }

    protected virtual Model NewInstanceForHydration() => (Model)(Activator.CreateInstance(GetType()) ??
        throw new InvalidOperationException("Models require a parameterless constructor."));

    protected virtual IReadOnlyCollection<string> Fillable => [];
    protected virtual IReadOnlyCollection<string> Guarded => ["*"];
    protected virtual IReadOnlyDictionary<string, string> Casts => new Dictionary<string, string>();
    private Dictionary<string, string> runtimeCasts = new(StringComparer.Ordinal);
    public Model MergeCasts(IReadOnlyDictionary<string, string> casts)
    {
        ArgumentNullException.ThrowIfNull(casts);
        MergeCachedAccessors();
        foreach (var (key, cast) in casts) runtimeCasts[key] = cast;
        accessorCache.Clear();
        return this;
    }
    private bool TryCast(string key, out string cast)
    {
        if (runtimeCasts.TryGetValue(key, out cast!) || Casts.TryGetValue(key, out cast!)) return true;
        if (Incrementing && key == KeyName) { cast = KeyType; return true; }
        cast = "";
        return false;
    }
    protected virtual IReadOnlyDictionary<string, IAttributeCast> CustomCasts => new Dictionary<string, IAttributeCast>();
    protected virtual IReadOnlyDictionary<string, ModelAttribute> AttributeAccessors => new Dictionary<string, ModelAttribute>();
    protected virtual IReadOnlyCollection<string> Appends => [];
    private HashSet<string> appended = new(StringComparer.Ordinal);

    public Model Append(params string[] names)
    {
        Array.ForEach(names, name => ArgumentException.ThrowIfNullOrEmpty(name));
        appended.UnionWith(names);
        return this;
    }
    protected virtual string DateFormat => "yyyy-MM-dd HH:mm:ss";
    protected virtual IReadOnlyCollection<string> Hidden => [];
    protected virtual IReadOnlyCollection<string> Visible => [];
    private HashSet<string>? hidden;
    private HashSet<string>? visible;

    public Model SetHidden(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        hidden = new(names, StringComparer.Ordinal);
        return this;
    }

    public Model SetVisible(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        visible = new(names, StringComparer.Ordinal);
        return this;
    }

    public Model MakeHidden(params string[] names)
    {
        hidden ??= new(Hidden, StringComparer.Ordinal);
        hidden.UnionWith(names);
        return this;
    }

    public Model MakeVisible(params string[] names)
    {
        hidden ??= new(Hidden, StringComparer.Ordinal);
        hidden.ExceptWith(names);
        visible ??= new(Visible, StringComparer.Ordinal);
        if (visible.Count > 0) visible.UnionWith(names);
        return this;
    }

    public IReadOnlyDictionary<string, object?> ToDictionary() =>
        SerializeModel(new HashSet<Model>(ReferenceEqualityComparer.Instance));

    private IReadOnlyDictionary<string, object?> SerializeModel(HashSet<Model> path)
    {
        var excluded = hidden ?? new HashSet<string>(Hidden, StringComparer.Ordinal);
        var included = visible ?? new HashSet<string>(Visible, StringComparer.Ordinal);
        bool IsVisible(string key) => !excluded.Contains(key) && (included.Count == 0 || included.Contains(key));
        var result = attributes.Keys.Concat(Appends).Concat(appended).Distinct(StringComparer.Ordinal).Where(IsVisible)
            .ToDictionary(key => key, SerializeAttribute, StringComparer.Ordinal);
        if (!path.Add(this)) return result;
        try
        {
            foreach (var (name, value) in relations.Where(pair => IsVisible(pair.Key)))
            {
                result[SnakeName(name)] = value switch
                {
                    Model model => model.SerializeModel(path),
                    IEnumerable<Model> models => models.Select(model => model.SerializeModel(path)).ToArray(),
                    _ => value
                };
            }
            return result;
        }
        finally { path.Remove(this); }
    }

    public string ToJson() => JsonSerializer.Serialize(ToDictionary());

    protected virtual string SerializeDate(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);

    private object? SerializeAttribute(string key)
    {
        var value = GetAttribute(key);
        if (value is DateTimeOffset date && TryCast(key, out var cast) &&
            cast is "date" or "immutable_date" or "datetime" or "immutable_datetime")
            return SerializeDate(date);
        return value;
    }

    public bool IsFillable(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (Fillable.Contains(key, StringComparer.Ordinal)) return true;
        if (IsGuarded(key)) return false;
        return Fillable.Count == 0 && !key.Contains('.') && !key.StartsWith('_');
    }

    public bool IsGuarded(string key) => Guarded.Contains("*", StringComparer.Ordinal) ||
        Guarded.Contains(key, StringComparer.OrdinalIgnoreCase);

    public Model Fill(IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var totallyGuarded = Fillable.Count == 0 && Guarded.Count == 1 && Guarded.Contains("*");
        foreach (var (key, value) in values)
        {
            if (IsFillable(key)) SetAttribute(key, value);
            else if (totallyGuarded)
                throw new MassAssignmentException($"Add [{key}] to the fillable attributes of [{GetType().Name}].");
        }
        return this;
    }

    private Dictionary<string, object?> attributes = new(StringComparer.Ordinal);
    private Dictionary<string, object?> original = new(StringComparer.Ordinal);
    private Dictionary<string, object?> changes = new(StringComparer.Ordinal);

    public object? this[string key]
    {
        get => GetAttribute(key);
        set => SetAttribute(key, value);
    }

    public object? GetAttribute(string key)
    {
        attributes.TryGetValue(key, out var value);
        if (AttributeAccessors.TryGetValue(key, out var accessor) && accessor.Get is not null)
        {
            if (accessor.Cache && accessorCache.TryGetValue(key, out var cached)) return cached;
            var result = accessor.Get(value);
            if (accessor.Cache) accessorCache[key] = result;
            return result;
        }
        return attributes.ContainsKey(key) || CustomCasts.ContainsKey(key) ? CastAttribute(key, value) : relations.GetValueOrDefault(key);
    }
    public object? GetOriginal(string key, object? defaultValue = null) =>
        original.TryGetValue(key, out var value) ? CastAttribute(key, value, Snapshot(original)) : defaultValue;
    public IReadOnlyDictionary<string, object?> GetAttributes()
    {
        MergeCachedAccessors();
        return Snapshot(attributes);
    }
    public IReadOnlyDictionary<string, object?> GetOriginal() => Snapshot(original);
    public object? GetRawOriginal(string key, object? defaultValue = null) => original.GetValueOrDefault(key, defaultValue);
    public IReadOnlyDictionary<string, object?> GetRawOriginal() => Snapshot(original);
    public IReadOnlyDictionary<string, object?> GetChanges() => Snapshot(changes);

    public Model SetAttribute(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        MergeCachedAccessors();
        accessorCache.Clear();
        if (AttributeAccessors.TryGetValue(key, out var accessor) && accessor.Set is not null)
        {
            StoreAccessorResult(key, accessor.Set(value));
            return this;
        }
        if (!runtimeCasts.ContainsKey(key) && CustomCasts.TryGetValue(key, out var custom))
        {
            StoreAccessorResult(key, custom.Set(this, key, value, Snapshot(attributes)));
            return this;
        }
        if (key.Contains("->", StringComparison.Ordinal))
        {
            var segments = key.Split("->", StringSplitOptions.None);
            if (segments.Any(string.IsNullOrEmpty)) throw new ArgumentException("JSON attribute paths require nonempty segments.", nameof(key));
            var root = attributes.TryGetValue(segments[0], out var stored) && stored is string json
                ? JsonNode.Parse(json) as JsonObject ?? new JsonObject() : new JsonObject();
            var node = root;
            foreach (var segment in segments.Skip(1).SkipLast(1))
            {
                if (node[segment] is not JsonObject child) node[segment] = child = new JsonObject();
                node = child;
            }
            node[segments[^1]] = JsonSerializer.SerializeToNode(value);
            attributes[segments[0]] = root.ToJsonString();
            return this;
        }
        if (value is not null && TryCast(key, out var dateCast) &&
            dateCast is "date" or "datetime" or "immutable_date" or "immutable_datetime")
            value = AsDateTime(value).ToString(DateFormat, CultureInfo.InvariantCulture);
        if (value is not null && IsJsonCast(key)) value = JsonSerializer.Serialize(value);
        attributes[key] = value;
        return this;
    }

    public Model ForceFill(IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var (key, value) in values) SetAttribute(key, value);
        return this;
    }

    public Model SetRawAttributes(IReadOnlyDictionary<string, object?> values, bool sync = false)
    {
        ArgumentNullException.ThrowIfNull(values);
        attributes = new(values, StringComparer.Ordinal);
        accessorCache.Clear();
        if (sync) SyncOriginal();
        return this;
    }

    public Model SyncOriginal() { MergeCachedAccessors(); original = new(attributes, StringComparer.Ordinal); return this; }

    public Model SyncOriginalAttribute(string key) => SyncOriginalAttributes(key);

    public Model SyncOriginalAttributes(params string[] keys)
    {
        MergeCachedAccessors();
        foreach (var key in keys) original[key] = attributes.GetValueOrDefault(key);
        return this;
    }

    public IReadOnlyDictionary<string, object?> GetDirty()
    {
        MergeCachedAccessors();
        return attributes.Where(pair => !original.TryGetValue(pair.Key, out var value) ||
            !Equivalent(CastAttribute(pair.Key, pair.Value), CastAttribute(pair.Key, value, Snapshot(original))))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
    }

    public bool IsDirty(params string[] keys) => ContainsChanges(GetDirty(), keys);
    public bool IsClean(params string[] keys) => !IsDirty(keys);
    public Model SyncChanges() { changes = new(GetDirty(), StringComparer.Ordinal); return this; }
    public bool WasChanged(params string[] keys) => ContainsChanges(changes, keys);

    private object? CastAttribute(string key, object? value, IReadOnlyDictionary<string, object?>? source = null)
    {
        if (!runtimeCasts.ContainsKey(key) && CustomCasts.TryGetValue(key, out var custom))
            return custom.Get(this, key, value, source ?? Snapshot(attributes));
        if (value is null || !TryCast(key, out var cast)) return value;
        var definition = cast.Split(':', 2);
        return definition[0] switch
        {
            "datetime" or "immutable_datetime" => (object)AsDateTime(value),
            "date" or "immutable_date" => (object)new DateTimeOffset(AsDateTime(value).Date, TimeSpan.Zero),
            "timestamp" => (object)AsDateTime(value).ToUnixTimeSeconds(),
            "array" or "json" or "object" => (object?)JsonNode.Parse(Convert.ToString(value, CultureInfo.InvariantCulture)!),
            "int" or "integer" => checked((long)decimal.Truncate(Convert.ToDecimal(value, CultureInfo.InvariantCulture))),
            "real" or "float" or "double" => Convert.ToDouble(value, CultureInfo.InvariantCulture),
            "bool" or "boolean" => value switch
            {
                string text => text.Length > 0 && text != "0",
                bool boolean => boolean,
                _ => Convert.ToDecimal(value, CultureInfo.InvariantCulture) != 0
            },
            "string" => value is bool boolean ? (boolean ? "1" : "") : Convert.ToString(value, CultureInfo.InvariantCulture),
            "decimal" => Math.Round(Convert.ToDecimal(value, CultureInfo.InvariantCulture),
                definition.Length == 2 ? int.Parse(definition[1], CultureInfo.InvariantCulture) : 2,
                MidpointRounding.AwayFromZero).ToString("F" + (definition.Length == 2 ? definition[1] : "2"), CultureInfo.InvariantCulture),
            _ => throw new InvalidOperationException($"Unsupported attribute cast [{cast}] for [{key}].")
        };
    }

    private static bool ContainsChanges(IReadOnlyDictionary<string, object?> values, string[] keys) =>
        keys.Length == 0 ? values.Count > 0 : keys.Any(values.ContainsKey);

    private static bool Equivalent(object? current, object? previous)
    {
        if (current is JsonNode leftNode && previous is JsonNode rightNode)
            return JsonNode.DeepEquals(leftNode, rightNode);
        if (Equals(current, previous)) return true;
        if (current is null || previous is null) return false;
        var left = Convert.ToString(current, CultureInfo.InvariantCulture);
        var right = Convert.ToString(previous, CultureInfo.InvariantCulture);
        return current is not bool && previous is not bool &&
            decimal.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out _) &&
            decimal.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out _) &&
            string.Equals(left, right, StringComparison.Ordinal);
    }

    private static IReadOnlyDictionary<string, object?> Snapshot(Dictionary<string, object?> values) =>
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(new Dictionary<string, object?>(values, StringComparer.Ordinal));

    private bool IsJsonCast(string key) => TryCast(key, out var cast) && cast is "array" or "json" or "object";

    private DateTimeOffset AsDateTime(object value) => value switch
    {
        DateTimeOffset timestamp => timestamp,
        DateTime date => new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc)),
        DateOnly date => new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
        byte or short or int or long or uint => DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(value, CultureInfo.InvariantCulture)),
        string text when DateTimeOffset.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed) => parsed,
        _ => DateTimeOffset.Parse(Convert.ToString(value, CultureInfo.InvariantCulture)!, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal)
    };
}
