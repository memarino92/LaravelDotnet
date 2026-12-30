using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public class ModelQuery<T> where T : Model, new()
{
    private readonly DbConnection connection;
    private readonly DbTransaction? transaction;
    private readonly string modelTable;
    private readonly string tableQualifier;
    private readonly string scopePath;
    private int nextRelationshipScope;
    private readonly List<Action<IReadOnlyList<T>>> eagerLoads = [];
    private int trashedMode;
    private string? eagerGroupColumn;
    internal ModelQuery<T> ForEagerGroup(string column) { eagerGroupColumn = column; return this; }
    public ModelQuery<T> WithTrashed() { trashedMode = 1; return this; }
    public ModelQuery<T> OnlyTrashed() { trashedMode = 2; return this; }
    public ModelQuery<T> WithoutTrashed() { trashedMode = 0; return this; }
    protected virtual void ApplyScopes()
    {
        var model = new T();
        QueryBuilder.SetModelNullScope(model.UsesSoftDeletes && trashedMode != 1 ? QualifyColumn(model.DeletedAtColumn) : null, trashedMode == 2);
    }

    public ModelQuery<T> WithBelongsTo<TRelated>(string name, string? foreignKey = null, string? ownerKey = null,
        Action<ModelQuery<TRelated>>? configure = null, ModelDefault<TRelated>? defaultModel = null) where TRelated : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ownerKey ??= new TRelated().KeyName;
        foreignKey ??= name + "_" + ownerKey;
        eagerLoads.Add(models =>
        {
            foreach (var model in models) model.SetRelation(name, defaultModel?.Create(model, EventDispatcher));
            var keys = models.Select(model => model.GetAttribute(foreignKey)).Where(value => value is not null).Distinct().ToArray();
            var related = new ModelQuery<TRelated>(connection, transaction) { EventDispatcher = EventDispatcher };
            related.QueryBuilder.WhereIn(ownerKey, keys);
            configure?.Invoke(related);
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
        return this;
    }

    private static string? MatchKey(object? value) => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);

    public ModelQuery<T> WithMorphTo(string name, MorphMap types, string? typeColumn = null,
        string? idColumn = null, string? ownerKey = null, Action<MorphToRelation>? configure = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(types);
        eagerLoads.Add(models =>
        {
            var relation = new MorphToRelation(new T(), connection, name, types, typeColumn, idColumn, ownerKey, transaction)
                { EventDispatcher = EventDispatcher };
            configure?.Invoke(relation);
            relation.Load(models.Cast<Model>().ToArray());
        });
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
        eagerLoads.Add(models =>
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
            var related = relation.Get();
            var lookup = related.ToLookup(model => MatchKey(((Pivot)model.GetRelation(relation.PivotAccessor)!)
                .GetAttribute(relation.ForeignPivotKey)), StringComparer.Ordinal);
            foreach (var model in models)
            {
                var key = model.GetAttribute(relation.ParentKey);
                if (key is not null) model.SetRelation(name, lookup[MatchKey(key)].ToArray());
            }
        });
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
        eagerLoads.Add(models =>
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
        eagerLoads.Add(models =>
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
            related.QueryBuilder.WhereIn(foreignKey, keys);
            if (morphTypeColumn is not null) related.QueryBuilder.Where(morphTypeColumn, parent.MorphClass);
            related.ForEagerGroup(foreignKey);
            if (one) related.Limit(1);
            configure?.Invoke(related);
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
        return this;
    }

    public SqliteQueryBuilder QueryBuilder { get; }
    public LaravelDotnet.Events.EventDispatcher? EventDispatcher { get; set; }

    public ModelQuery(DbConnection connection, DbTransaction? transaction = null) : this(connection, transaction, null, "r") { }

    private ModelQuery(DbConnection connection, DbTransaction? transaction, string? alias, string scopePath)
    {
        ArgumentNullException.ThrowIfNull(connection);
        this.connection = connection;
        this.transaction = transaction;
        modelTable = new T().Table;
        tableQualifier = alias ?? modelTable;
        this.scopePath = scopePath;
        QueryBuilder = new(alias is null ? modelTable : modelTable + " as " + alias);
    }

    public string Qualify(string column) => column.Contains('.') ? column : tableQualifier + "." + column;

    private ModelQuery<TRelated> NewRelatedQuery<TRelated>() where TRelated : Model, new()
    {
        var path = FormattableString.Invariant($"{scopePath}_{nextRelationshipScope++}");
        var alias = new TRelated().Table == modelTable ? "laravel_" + path : null;
        return new(connection, transaction, alias, path) { EventDispatcher = EventDispatcher };
    }

    public ModelQuery<T> WhereHasMany<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddManyExistence(configure, foreignKey, localKey, comparison, count, false);
    public ModelQuery<T> OrWhereHasMany<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddManyExistence(configure, foreignKey, localKey, comparison, count, true);
    public ModelQuery<T> WhereDoesntHaveMany<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null) where TRelated : Model, new() =>
        AddManyExistence(configure, foreignKey, localKey, "<", 1, false);
    public ModelQuery<T> OrWhereDoesntHaveMany<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null) where TRelated : Model, new() =>
        AddManyExistence(configure, foreignKey, localKey, "<", 1, true);
    public ModelQuery<T> WhereHasOne<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        WhereHasMany(configure, foreignKey, localKey, comparison, count);
    public ModelQuery<T> WhereDoesntHaveOne<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? localKey = null) where TRelated : Model, new() =>
        WhereDoesntHaveMany(configure, foreignKey, localKey);

    private ModelQuery<T> AddManyExistence<TRelated>(Action<ModelQuery<TRelated>>? configure,
        string? foreignKey, string? localKey, string comparison, long count, bool or) where TRelated : Model, new()
    {
        var related = NewRelatedQuery<TRelated>();
        configure?.Invoke(related);
        related.QueryBuilder.GroupWhereClauses();
        related.QueryBuilder.WhereColumn(related.Qualify(foreignKey ?? new T().GetForeignKey()), Qualify(localKey ?? new T().KeyName));
        return AddRelationshipPredicate(related, comparison, count, or);
    }

    public ModelQuery<T> WhereHasBelongsTo<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? ownerKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddBelongsToExistence(configure, foreignKey, ownerKey, comparison, count, false);
    public ModelQuery<T> OrWhereHasBelongsTo<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? ownerKey = null, string comparison = ">=", long count = 1) where TRelated : Model, new() =>
        AddBelongsToExistence(configure, foreignKey, ownerKey, comparison, count, true);
    public ModelQuery<T> WhereDoesntHaveBelongsTo<TRelated>(Action<ModelQuery<TRelated>>? configure = null,
        string? foreignKey = null, string? ownerKey = null) where TRelated : Model, new() =>
        AddBelongsToExistence(configure, foreignKey, ownerKey, "<", 1, false);

    private ModelQuery<T> AddBelongsToExistence<TRelated>(Action<ModelQuery<TRelated>>? configure,
        string? foreignKey, string? ownerKey, string comparison, long count, bool or) where TRelated : Model, new()
    {
        var related = NewRelatedQuery<TRelated>();
        configure?.Invoke(related);
        related.QueryBuilder.GroupWhereClauses();
        related.QueryBuilder.WhereColumn(related.Qualify(ownerKey ?? new TRelated().KeyName),
            Qualify(foreignKey ?? new TRelated().GetForeignKey()));
        return AddRelationshipPredicate(related, comparison, count, or);
    }

    private ModelQuery<T> AddRelationshipPredicate<TRelated>(ModelQuery<TRelated> related,
        string comparison, long count, bool or) where TRelated : Model, new()
    {
        related.ApplyScopes();
        if (count == 1 && comparison is ">=" or "<")
        {
            if (comparison == "<")
            {
                if (or) QueryBuilder.OrWhereNotExists(related.QueryBuilder);
                else QueryBuilder.WhereNotExists(related.QueryBuilder);
            }
            else if (or) QueryBuilder.OrWhereExists(related.QueryBuilder);
            else QueryBuilder.WhereExists(related.QueryBuilder);
        }
        else QueryBuilder.WhereRelatedCount(related.QueryBuilder, comparison, count, or);
        return this;
    }

    public ModelQuery<T> Where(string column, object? value) { QueryBuilder.Where(column, value); return this; }
    public ModelQuery<T> Where(string column, string comparison, object? value) { QueryBuilder.Where(column, comparison, value); return this; }
    public ModelQuery<T> OrderBy(string column, string direction = "asc") { QueryBuilder.OrderBy(column, direction); return this; }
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
        ApplyScopes();
        var models = QueryBuilder.Get(connection, transaction: transaction).Select(Hydrate).ToArray();
        foreach (var load in eagerLoads) load(models);
        return models;
    }
    public T? First() => Limit(1).Get().FirstOrDefault();
    public T? Find(object id) => Where(QualifyColumn(new T().KeyName), id).First();
    public T FirstOrFail() => First() ?? throw new ModelNotFoundException(typeof(T));
    public T FindOrFail(object id) => Find(id) ?? throw new ModelNotFoundException(typeof(T), [id]);
    public long Count() { ApplyScopes(); return QueryBuilder.Count(connection, transaction: transaction); }
    public bool Exists() { ApplyScopes(); return QueryBuilder.Exists(connection, transaction); }

    public LaravelDotnet.Pagination.LengthAwarePaginator<T> Paginate(int perPage = 15, int page = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(perPage);
        page = Math.Max(1, page);
        ApplyScopes();
        var total = QueryBuilder.GetCountForPagination(connection, transaction: transaction);
        QueryBuilder.ForPage(page, perPage);
        var items = total == 0 ? Array.Empty<T>() : Get();
        return new(items, total, perPage, page);
    }

    public virtual T Create(IReadOnlyDictionary<string, object?> attributes)
    {
        var model = new T { EventDispatcher = EventDispatcher };
        model.Fill(attributes);
        PrepareForCreate(model);
        model.Save(connection, transaction);
        return model;
    }

    protected virtual void PrepareForCreate(T model) { }
    protected virtual void PrepareForRead() { }

    protected virtual string QualifyColumn(string column) => tableQualifier == modelTable ? column : Qualify(column);

    protected virtual T Hydrate(IReadOnlyDictionary<string, object?> row) => Model.Hydrate<T>(row, EventDispatcher);
}
