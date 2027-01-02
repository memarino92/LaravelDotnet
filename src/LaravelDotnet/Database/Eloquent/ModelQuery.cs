using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    private readonly DbConnection connection;
    private DbTransaction? transaction;
    private readonly string modelTable;
    private readonly string tableQualifier;
    private readonly string scopePath;
    private int nextRelationshipScope { get => queryState.nextRelationshipScope; set => queryState.nextRelationshipScope = value; }
    private Dictionary<string, EagerLoad> eagerLoads { get => queryState.eagerLoads; set => queryState.eagerLoads = value; }
    private bool softDeleteScopeRemoved { get => queryState.softDeleteScopeRemoved; set => queryState.softDeleteScopeRemoved = value; }
    private string? eagerGroupColumn { get => queryState.eagerGroupColumn; set => queryState.eagerGroupColumn = value; }
    internal ModelQuery<T> ForEagerGroup(string column) { eagerGroupColumn = column; return this; }
    public ModelQuery<T> WithTrashed() { softDeleteScopeRemoved = true; return this; }
    public ModelQuery<T> OnlyTrashed()
    {
        WithTrashed();
        if (new T() is { UsesSoftDeletes: true } model) QueryBuilder.WhereNotNull(QualifyColumn(model.DeletedAtColumn));
        return this;
    }
    public ModelQuery<T> WithoutTrashed()
    {
        WithTrashed();
        if (new T() is { UsesSoftDeletes: true } model) QueryBuilder.WhereNull(QualifyColumn(model.DeletedAtColumn));
        return this;
    }
    private bool registeredScopesApplied;
    private bool skipRegisteredScopes;
    public ModelQuery<T> WithoutGlobalScopes() { skipRegisteredScopes = true; return this; }
    protected virtual void ApplyScopes()
    {
        var model = Model.Create<T>();
        if (!skipRegisteredScopes && !registeredScopesApplied) { registeredScopesApplied = true; Model.ApplyRegisteredScopes(this); }
        QueryBuilder.SetModelNullScope(model.UsesSoftDeletes && !softDeleteScopeRemoved ? QualifyColumn(model.DeletedAtColumn) : null);
    }
    internal void ApplySubqueryScopes() => ApplyScopes();

    public ModelQuery<T> WithBelongsTo<TRelated>(string name, string? foreignKey = null, string? ownerKey = null,
        Action<ModelQuery<TRelated>>? configure = null, ModelDefault<TRelated>? defaultModel = null) where TRelated : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ownerKey ??= new TRelated().KeyName;
        foreignKey ??= name + "_" + ownerKey;
        RegisterEagerLoad(name, models =>
        {
            foreach (var model in models) model.SetRelation(name, defaultModel?.Create(model, EventDispatcher));
            var keys = models.Select(model => model.GetAttribute(foreignKey)).Where(value => value is not null).Distinct().ToArray();
            var related = new ModelQuery<TRelated>(connection, transaction) { EventDispatcher = EventDispatcher };
            related.QueryBuilder.WhereIn(ownerKey, keys);
            configure?.Invoke(related);
            related.SkipEagerLoads = deferNestedEagerLoads;
            var owners = keys.Length == 0 ? [] : related.Get();
            var lookup = owners.Where(owner => owner.GetAttribute(ownerKey) is not null)
                .ToLookup(owner => MatchKey(owner.GetAttribute(ownerKey)), StringComparer.Ordinal);
            foreach (var model in models)
            {
                var key = model.GetAttribute(foreignKey);
                var owner = key is null ? null : lookup[MatchKey(key)].FirstOrDefault();
                if (owner is not null) model.SetRelation(name, owner);
            }
        });
        SetNestedLoader<TRelated, ModelQuery<TRelated>>(name, () => new(connection, transaction), configure);
        eagerRecipes[name] = target => target.WithBelongsTo(name, foreignKey, ownerKey, configure, defaultModel);
        return this;
    }

    private static string? MatchKey(object? value) => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);

    public ModelQuery<T> WithMorphTo(string name, MorphMap types, string? typeColumn = null,
        string? idColumn = null, string? ownerKey = null, Action<MorphToRelation>? configure = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(types);
        RegisterEagerLoad(name, models =>
        {
            var relation = new MorphToRelation(new T(), connection, name, types, typeColumn, idColumn, ownerKey, transaction)
                { EventDispatcher = EventDispatcher };
            configure?.Invoke(relation);
            relation.Load(models.Cast<Model>().ToArray(), deferNestedEagerLoads);
        });
        eagerLoads[name].Nested = models =>
        {
            var relation = new MorphToRelation(new T(), connection, name, types, typeColumn, idColumn, ownerKey, transaction)
                { EventDispatcher = EventDispatcher };
            configure?.Invoke(relation);
            relation.LoadNestedMissing(models.Cast<Model>().ToArray());
        };
        eagerRecipes[name] = target => target.WithMorphTo(name, types, typeColumn, idColumn, ownerKey, configure);
        return this;
    }

    public ModelQuery<T> WithBelongsToMany<TRelated>(string name, string? table = null,
        string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, Action<BelongsToManyRelation<TRelated>>? configure = null) where TRelated : Model, new()
        => WithPivotRelation<TRelated, BelongsToManyRelation<TRelated>>(name,
            () => BelongsToManyRelation<TRelated>.CreateRelation(new T(), connection, table, foreignPivotKey,
                relatedPivotKey, parentKey, relatedKey, transaction, constrainParent: false), configure);

    public ModelQuery<T> WithMorphToMany<TRelated>(string name, string morphName, string? table = null,
        string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string? typeColumn = null,
        Action<MorphToManyRelation<TRelated>>? configure = null) where TRelated : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(morphName);
        return WithPivotRelation<TRelated, MorphToManyRelation<TRelated>>(name,
            () => MorphToManyRelation<TRelated>.CreateMorphRelation(new T(), connection, morphName, table,
                foreignPivotKey, relatedPivotKey, parentKey, relatedKey, typeColumn, false, transaction, false), configure);
    }

    public ModelQuery<T> WithMorphedByMany<TRelated>(string name, string morphName, string? table = null,
        string? foreignPivotKey = null, string? relatedPivotKey = null, string? parentKey = null,
        string? relatedKey = null, string? typeColumn = null,
        Action<MorphToManyRelation<TRelated>>? configure = null) where TRelated : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(morphName);
        return WithPivotRelation<TRelated, MorphToManyRelation<TRelated>>(name,
            () => MorphToManyRelation<TRelated>.CreateMorphRelation(new T(), connection, morphName, table,
                foreignPivotKey, relatedPivotKey, parentKey, relatedKey, typeColumn, true, transaction, false), configure);
    }

    private ModelQuery<T> WithPivotRelation<TRelated, TRelation>(string name, Func<TRelation> factory,
        Action<TRelation>? configure) where TRelated : Model, new() where TRelation : BelongsToManyRelation<TRelated>
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        RegisterEagerLoad(name, models =>
        {
            foreach (var model in models) model.SetRelation(name, Array.Empty<TRelated>());
            if (models.Count == 0) return;
            var relation = factory();
            relation.EventDispatcher = EventDispatcher;
            var keys = models.Select(model => model.GetAttribute(relation.ParentKey))
                .Where(key => key is not null).Distinct().ToArray();
            if (keys.Length == 0) return;
            relation.QueryBuilder.WhereIn(relation.PivotTable + "." + relation.ForeignPivotKey, keys);
            relation.ForEagerGroup(relation.PivotTable + "." + relation.ForeignPivotKey);
            configure?.Invoke(relation);
            // The parent pivot key is required to match each joined row back to its parent.
            relation.WithPivot(relation.ForeignPivotKey, relation.RelatedPivotKey);
            relation.SkipEagerLoads = deferNestedEagerLoads;
            var related = relation.Get();
            var lookup = related.ToLookup(model => MatchKey(((Pivot)model.GetRelation(relation.PivotAccessor)!)
                .GetAttribute(relation.ForeignPivotKey)), StringComparer.Ordinal);
            foreach (var model in models)
            {
                var key = model.GetAttribute(relation.ParentKey);
                if (key is not null) model.SetRelation(name, lookup[MatchKey(key)].ToArray());
            }
        });
        SetNestedLoader<TRelated, TRelation>(name, factory, configure);
        eagerRecipes[name] = target => target.WithPivotRelation<TRelated, TRelation>(name, factory, configure);
        return this;
    }

    public ModelQuery<T> WithHasManyThrough<TRelated, TThrough>(string name, string? firstKey = null,
        string? secondKey = null, string? localKey = null, string? secondLocalKey = null,
        Action<HasManyThroughRelation<TRelated, TThrough>>? configure = null)
        where TRelated : Model, new() where TThrough : Model, new() =>
        WithThroughRelation<TRelated, TThrough, HasManyThroughRelation<TRelated, TThrough>>(name,
            () => new(new T(), connection, firstKey, secondKey, localKey, secondLocalKey, transaction, false),
            configure, false, null);

    public ModelQuery<T> WithHasOneThrough<TRelated, TThrough>(string name, string? firstKey = null,
        string? secondKey = null, string? localKey = null, string? secondLocalKey = null,
        Action<HasOneThroughRelation<TRelated, TThrough>>? configure = null, ModelDefault<TRelated>? defaultModel = null)
        where TRelated : Model, new() where TThrough : Model, new() =>
        WithThroughRelation<TRelated, TThrough, HasOneThroughRelation<TRelated, TThrough>>(name,
            () => new(new T(), connection, firstKey, secondKey, localKey, secondLocalKey, transaction, false),
            configure, true, defaultModel);

    private ModelQuery<T> WithThroughRelation<TRelated, TThrough, TRelation>(string name, Func<TRelation> factory,
        Action<TRelation>? configure, bool one, ModelDefault<TRelated>? defaultModel)
        where TRelated : Model, new() where TThrough : Model, new()
        where TRelation : HasOneOrManyThroughRelation<TRelated, TThrough>
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        RegisterEagerLoad(name, models =>
        {
            foreach (var model in models) model.SetRelation(name, one
                ? defaultModel?.Create(model, EventDispatcher) : Array.Empty<TRelated>());
            if (models.Count == 0) return;
            var relation = factory();
            relation.EventDispatcher = EventDispatcher;
            var keys = models.Select(model => model.GetAttribute(relation.LocalKey))
                .Where(key => key is not null).Distinct().ToArray();
            if (keys.Length == 0) return;
            relation.QueryBuilder.WhereIn(relation.QualifiedFirstKey, keys);
            relation.ForEagerGroup(relation.QualifiedFirstKey);
            if (one) relation.Limit(1);
            configure?.Invoke(relation);
            relation.EnsureThroughKey();
            relation.SkipEagerLoads = deferNestedEagerLoads;
            var lookup = relation.Get().ToLookup(model => MatchKey(model.GetAttribute("laravel_through_key")), StringComparer.Ordinal);
            foreach (var model in models)
            {
                var key = model.GetAttribute(relation.LocalKey);
                if (key is null) continue;
                var related = lookup[MatchKey(key)].ToArray();
                if (!one) model.SetRelation(name, related);
                else if (related.Length > 0) model.SetRelation(name, related[0]);
            }
        });
        SetNestedLoader<TRelated, TRelation>(name, factory, configure);
        eagerRecipes[name] = target => target.WithThroughRelation<TRelated, TThrough, TRelation>(name, factory, configure, one, defaultModel);
        return this;
    }

    public ModelQuery<T> WithHasMany<TRelated>(string name, string? foreignKey = null, string? localKey = null,
        Action<ModelQuery<TRelated>>? configure = null) where TRelated : Model, new()
        => WithHasOneOrMany(name, foreignKey, localKey, configure, false, null);

    public ModelQuery<T> WithHasOne<TRelated>(string name, string? foreignKey = null, string? localKey = null,
        Action<ModelQuery<TRelated>>? configure = null, ModelDefault<TRelated>? defaultModel = null) where TRelated : Model, new()
        => WithHasOneOrMany(name, foreignKey, localKey, configure, true, defaultModel);

    public ModelQuery<T> WithMorphMany<TRelated>(string name, string morphName, string? typeColumn = null,
        string? idColumn = null, string? localKey = null, Action<ModelQuery<TRelated>>? configure = null) where TRelated : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(morphName);
        return WithHasOneOrMany(name, idColumn ?? morphName + "_id", localKey, configure, false, null,
            typeColumn ?? morphName + "_type");
    }

    public ModelQuery<T> WithMorphOne<TRelated>(string name, string morphName, string? typeColumn = null,
        string? idColumn = null, string? localKey = null, Action<ModelQuery<TRelated>>? configure = null,
        ModelDefault<TRelated>? defaultModel = null) where TRelated : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(morphName);
        return WithHasOneOrMany(name, idColumn ?? morphName + "_id", localKey, configure, true, defaultModel,
            typeColumn ?? morphName + "_type");
    }

    private ModelQuery<T> WithHasOneOrMany<TRelated>(string name, string? foreignKey, string? localKey,
        Action<ModelQuery<TRelated>>? configure, bool one, ModelDefault<TRelated>? defaultModel,
        string? morphTypeColumn = null) where TRelated : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var parent = new T();
        foreignKey ??= parent.GetForeignKey();
        localKey ??= parent.KeyName;
        RegisterEagerLoad(name, models =>
        {
            if (one)
                foreach (var model in models)
                    model.SetRelation(name, defaultModel?.Create(model, EventDispatcher, child =>
                    {
                        child.SetAttribute(foreignKey, model.GetAttribute(localKey));
                        if (morphTypeColumn is not null) child.SetAttribute(morphTypeColumn, model.MorphClass);
                    }));
            var keys = models.Select(model => model.GetAttribute(localKey)).Where(value => value is not null).Distinct().ToArray();
            var related = new ModelQuery<TRelated>(connection, transaction) { EventDispatcher = EventDispatcher };
            related.ForOneOfMany(morphTypeColumn is null ? [foreignKey] : [foreignKey, morphTypeColumn]);
            related.QueryBuilder.WhereIn(related.Qualify(foreignKey), keys);
            if (morphTypeColumn is not null) related.QueryBuilder.Where(related.Qualify(morphTypeColumn), parent.MorphClass);
            related.ForEagerGroup(related.Qualify(foreignKey));
            if (one) related.Limit(1);
            configure?.Invoke(related);
            related.SkipEagerLoads = deferNestedEagerLoads;
            var children = keys.Length == 0 ? [] : related.Get();
            var lookup = children.Where(child => child.GetAttribute(foreignKey) is not null)
                .ToLookup(child => MatchKey(child.GetAttribute(foreignKey)), StringComparer.Ordinal);
            foreach (var model in models)
            {
                var key = model.GetAttribute(localKey);
                var matches = key is null ? Array.Empty<TRelated>() : lookup[MatchKey(key)].ToArray();
                if (!one) model.SetRelation(name, matches);
                else if (matches.Length > 0) model.SetRelation(name, matches[0]);
            }
        });
        SetNestedLoader<TRelated, ModelQuery<TRelated>>(name,
            () => new ModelQuery<TRelated>(connection, transaction).ForOneOfMany(morphTypeColumn is null ? [foreignKey] : [foreignKey, morphTypeColumn]), configure);
        eagerRecipes[name] = target => target.WithHasOneOrMany(name, foreignKey, localKey, configure, one, defaultModel, morphTypeColumn);
        return this;
    }

    public SqliteQueryBuilder QueryBuilder { get => queryState.Builder; private set => queryState.Builder = value; }
    public LaravelDotnet.Events.EventDispatcher? EventDispatcher { get => queryState.Events; set => queryState.Events = value; }

    public ModelQuery(DbConnection connection, DbTransaction? transaction = null) : this(connection, transaction, null, "r") { }

    internal ModelQuery(DbConnection connection, DbTransaction? transaction, string? alias, string scopePath)
    {
        ArgumentNullException.ThrowIfNull(connection);
        this.connection = connection;
        this.transaction = transaction;
        modelTable = new T().Table;
        tableQualifier = alias ?? modelTable;
        this.scopePath = scopePath;
        QueryBuilder = new(alias is null ? modelTable : modelTable + " as " + alias);
    }

    protected string QueryTable => tableQualifier;
    protected DbConnection QueryConnection => connection;
    protected DbTransaction? QueryTransaction => transaction;

    public string Qualify(string column) => column.Contains('.') ? column : tableQualifier + "." + column;

    public ModelQuery<T> Where(string column, object? value) { QueryBuilder.Where(column, value); return this; }
    public ModelQuery<T> Where(string column, string comparison, object? value) { QueryBuilder.Where(column, comparison, value); return this; }
    public ModelQuery<T> OrderBy(string column, string direction = "asc") { QueryBuilder.OrderBy(column, direction); return this; }
    public ModelQuery<T> Latest(string? column = null) => OrderBy(TimestampOrderColumn(column), "desc");
    public ModelQuery<T> Oldest(string? column = null) => OrderBy(TimestampOrderColumn(column));
    private string TimestampOrderColumn(string? column)
    {
        if (column is not null) return column;
        var timestamp = new T().CreatedAtColumn ?? "created_at";
        return QueryBuilder.HasJoins && !QueryBuilder.HasUnions && !QueryBuilder.HasSubquerySource ? Qualify(timestamp) : timestamp;
    }
    public ModelQuery<T> Limit(long count)
    {
        if (eagerGroupColumn is not null) QueryBuilder.GroupLimit(count, eagerGroupColumn);
        else QueryBuilder.Limit(count);
        return this;
    }
    public ModelQuery<T> Offset(long count) { QueryBuilder.Offset(count); return this; }
    public IReadOnlyList<T> Get()
    {
        PrepareForRead();
        return ReadPreparedModels();
    }
    private IReadOnlyList<T> ReadPreparedModels()
    {
        ApplyScopes();
        var models = QueryBuilder.Get(connection, transaction: transaction).Select(Hydrate).ToArray();
        return SkipEagerLoads ? models : Load(models);
    }
    public T? First() => Limit(1).Get().FirstOrDefault();
    public T? Find(object id) => Where(QualifyColumn(new T().KeyName), id).First();
    public T FirstOrFail() => First() ?? throw new ModelNotFoundException(typeof(T));
    public T FindOrFail(object id) => Find(id) ?? throw new ModelNotFoundException(typeof(T), [id]);
    public long Count() { ApplyScopes(); return QueryBuilder.Count(connection, transaction: transaction); }
    public bool Exists() { ApplyScopes(); return QueryBuilder.Exists(connection, transaction); }

    public LaravelDotnet.Pagination.Paginator<T> SimplePaginate(int? perPage = null, int page = 1, string pageName = "page")
    {
        var size = perPage is null or 0 ? new T().PerPage : perPage.Value;
        ArgumentOutOfRangeException.ThrowIfNegative(size); ArgumentNullException.ThrowIfNull(pageName);
        page = Math.Max(1, page);
        QueryBuilder.Offset(((long)page - 1) * size).Limit((long)size + 1);
        return new(Get(), size, page, new Dictionary<string, object?> { ["path"] = "/", ["pageName"] = pageName });
    }

    public LaravelDotnet.Pagination.LengthAwarePaginator<T> Paginate(int perPage = 0, int page = 1)
        => Paginate(perPage, page, "page");

    public LaravelDotnet.Pagination.LengthAwarePaginator<T> Paginate(int perPage, int page, string pageName, long? total = null)
    {
        if (perPage == 0) perPage = new T().PerPage;
        ArgumentOutOfRangeException.ThrowIfNegative(perPage);
        if (total < 0) throw new ArgumentOutOfRangeException(nameof(total));
        ArgumentNullException.ThrowIfNull(pageName);
        page = Math.Max(1, page);
        if (total is null)
        {
            var counted = CopyQuery(notify: false); counted.ApplyScopes();
            total = counted.QueryBuilder.GetCountForPagination(connection, transaction: transaction);
        }
        IReadOnlyList<T> items = Array.Empty<T>();
        if (total != 0) { QueryBuilder.ForPage(page, perPage); items = Get(); }
        return new LaravelDotnet.Pagination.LengthAwarePaginator<T>(items, total.Value, perPage, page).SetPageName(pageName);
    }

    public virtual T Create(IReadOnlyDictionary<string, object?> attributes)
    {
        var model = NewModelInstance(attributes, prepare: true);
        SaveCreatedModel(model);
        return model;
    }

    protected virtual void PrepareForCreate(T model) { }
    protected virtual void PrepareForRead()
    {
        if (IsOneOfMany) QueryBuilder.QualifySimpleSelection(tableQualifier);
    }

    protected virtual string QualifyColumn(string column) => tableQualifier == modelTable ? column : Qualify(column);

    protected virtual T Hydrate(IReadOnlyDictionary<string, object?> row) => Model.Hydrate<T>(row, EventDispatcher, queryCasts);
}
