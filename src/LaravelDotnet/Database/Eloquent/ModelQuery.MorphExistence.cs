namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WhereHasMorphTo<TRelated>(string name, MorphMap types, Action<ModelQuery<TRelated>>? configure = null,
        string? typeColumn = null, string? idColumn = null, string? ownerKey = null, string comparison = ">=", long count = 1)
        where TRelated : Model, new() => AddTypedMorphExistence(name, types, configure, typeColumn, idColumn, ownerKey, comparison, count, false);

    public ModelQuery<T> OrWhereHasMorphTo<TRelated>(string name, MorphMap types, Action<ModelQuery<TRelated>>? configure = null,
        string? typeColumn = null, string? idColumn = null, string? ownerKey = null, string comparison = ">=", long count = 1)
        where TRelated : Model, new() => AddTypedMorphExistence(name, types, configure, typeColumn, idColumn, ownerKey, comparison, count, true);

    public ModelQuery<T> WhereDoesntHaveMorphTo<TRelated>(string name, MorphMap types, Action<ModelQuery<TRelated>>? configure = null,
        string? typeColumn = null, string? idColumn = null, string? ownerKey = null) where TRelated : Model, new() =>
        AddTypedMorphExistence(name, types, configure, typeColumn, idColumn, ownerKey, "<", 1, false);

    public ModelQuery<T> OrWhereDoesntHaveMorphTo<TRelated>(string name, MorphMap types, Action<ModelQuery<TRelated>>? configure = null,
        string? typeColumn = null, string? idColumn = null, string? ownerKey = null) where TRelated : Model, new() =>
        AddTypedMorphExistence(name, types, configure, typeColumn, idColumn, ownerKey, "<", 1, true);

    private ModelQuery<T> AddTypedMorphExistence<TRelated>(string name, MorphMap types, Action<ModelQuery<TRelated>>? configure,
        string? typeColumn, string? idColumn, string? ownerKey, string comparison, long count, bool or) where TRelated : Model, new()
    {
        ArgumentNullException.ThrowIfNull(types);
        var registration = types.Resolve(new TRelated());
        return AddMorphExistence(name, types, options => { if (configure is not null) options.Constrain(configure); },
            [registration.Discriminator], typeColumn, idColumn, ownerKey, comparison, count, or);
    }

    public ModelQuery<T> WhereHasMorphTo(string name, MorphMap types, Action<MorphToRelation>? configure = null,
        IEnumerable<string>? discriminators = null, string? typeColumn = null, string? idColumn = null,
        string? ownerKey = null, string comparison = ">=", long count = 1) =>
        AddMorphExistence(name, types, configure, discriminators, typeColumn, idColumn, ownerKey, comparison, count, false);

    public ModelQuery<T> OrWhereHasMorphTo(string name, MorphMap types, Action<MorphToRelation>? configure = null,
        IEnumerable<string>? discriminators = null, string? typeColumn = null, string? idColumn = null,
        string? ownerKey = null, string comparison = ">=", long count = 1) =>
        AddMorphExistence(name, types, configure, discriminators, typeColumn, idColumn, ownerKey, comparison, count, true);

    public ModelQuery<T> WhereDoesntHaveMorphTo(string name, MorphMap types, Action<MorphToRelation>? configure = null,
        IEnumerable<string>? discriminators = null, string? typeColumn = null, string? idColumn = null, string? ownerKey = null) =>
        AddMorphExistence(name, types, configure, discriminators, typeColumn, idColumn, ownerKey, "<", 1, false);

    public ModelQuery<T> OrWhereDoesntHaveMorphTo(string name, MorphMap types, Action<MorphToRelation>? configure = null,
        IEnumerable<string>? discriminators = null, string? typeColumn = null, string? idColumn = null, string? ownerKey = null) =>
        AddMorphExistence(name, types, configure, discriminators, typeColumn, idColumn, ownerKey, "<", 1, true);

    private ModelQuery<T> AddMorphExistence(string name, MorphMap types, Action<MorphToRelation>? configure,
        IEnumerable<string>? discriminators, string? typeColumn, string? idColumn, string? ownerKey,
        string comparison, long count, bool or)
    {
        ArgumentNullException.ThrowIfNull(types);
        var options = new MorphToRelation(new T(), connection, name, types, typeColumn, idColumn, ownerKey, transaction)
            { EventDispatcher = EventDispatcher };
        configure?.Invoke(options);
        var registrations = discriminators is null ? types.Registrations()
            : discriminators.Distinct(StringComparer.Ordinal).Select(types.Resolve).ToArray();
        var includeNull = discriminators is null && (comparison == "<" && count >= 1 || comparison == "<=" && count >= 0
            || comparison == "=" && count == 0 || comparison == "!=" && count >= 1);
        Action<SqliteQueryBuilder> predicate = group =>
        {
            if (registrations.Count == 0)
            {
                // Comparing zero keeps empty selections consistent for every supported count operator.
                group.WhereRelatedCount(new SqliteQueryBuilder(modelTable).WhereRaw("0 = 1"), comparison, count, false);
                return;
            }
            foreach (var registration in registrations)
            {
                var relatedTable = registration.NewModel().Table;
                var scope = NewRelationshipScope(relatedTable);
                var related = options.BuildOwnerQuery(registration, scope.Alias, scope.Path);
                related.GroupWhereClauses();
                related.WhereColumn((scope.Alias ?? relatedTable) + "." + (ownerKey ?? registration.OwnerKey), Qualify(options.ForeignKeyName));
                group.OrWhere(branch =>
                {
                    branch.Where(Qualify(options.MorphType), registration.Discriminator);
                    if (count == 1 && comparison == ">=") branch.WhereExists(related);
                    else if (count == 1 && comparison == "<") branch.WhereNotExists(related);
                    else branch.WhereRelatedCount(related, comparison, count, false);
                });
            }
            if (includeNull) group.OrWhere(Qualify(options.MorphType), null);
        };
        if (or) QueryBuilder.OrWhere(predicate);
        else QueryBuilder.Where(predicate);
        return this;
    }
}
