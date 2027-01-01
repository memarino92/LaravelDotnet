namespace LaravelDotnet.Database.Eloquent;

public partial class Pivot : Model
{
    private string? table;
    private string? createdAt;
    private string? updatedAt;
    private TimeProvider clock = TimeProvider.System;
    public string ForeignKeyName { get; protected set; } = "";
    public string RelatedKeyName { get; protected set; } = "";
    public string? MorphType { get; protected set; }
    public string? MorphDiscriminator { get; protected set; }

    internal Pivot SetMorphScope(string type, string discriminator)
    { MorphType = type; MorphDiscriminator = discriminator; return this; }
    public override string Table => table ?? base.Table;
    public override bool Incrementing => false;
    public override bool Timestamps => createdAt is not null;
    public override string? CreatedAtColumn => createdAt;
    public override string? UpdatedAtColumn => updatedAt;
    protected override IReadOnlyCollection<string> Guarded => [];
    public override string GetForeignKey() => ForeignKeyName;

    internal static Pivot FromRow(string table, string foreignKey, string relatedKey,
        IReadOnlyDictionary<string, object?> attributes, string? createdAt, string? updatedAt, TimeProvider clock)
    {
        var pivot = Hydrate<Pivot>(attributes);
        pivot.table = table;
        pivot.ForeignKeyName = foreignKey;
        pivot.RelatedKeyName = relatedKey;
        pivot.createdAt = createdAt;
        pivot.updatedAt = updatedAt;
        pivot.clock = clock;
        return pivot;
    }

    protected override SqliteQueryBuilder SetKeysForSaveQuery(SqliteQueryBuilder query)
    {
        if (GetAttributes().ContainsKey(KeyName)) query = base.SetKeysForSaveQuery(query);
        else
        {
            var foreign = GetOriginal(ForeignKeyName, GetAttribute(ForeignKeyName));
            var related = GetOriginal(RelatedKeyName, GetAttribute(RelatedKeyName));
            if (foreign is null || related is null) throw new InvalidOperationException("Persisting a pivot requires both keys.");
            query.Where(ForeignKeyName, foreign).Where(RelatedKeyName, related);
        }
        if (MorphType is not null) query.Where(MorphType, MorphDiscriminator);
        return query;
    }

    protected override Model NewInstanceForHydration()
    {
        var pivot = (Pivot)(Activator.CreateInstance(GetType()) ?? throw new InvalidOperationException("A pivot requires a public parameterless constructor."));
        pivot.table = Table; pivot.ForeignKeyName = ForeignKeyName; pivot.RelatedKeyName = RelatedKeyName;
        pivot.createdAt = createdAt; pivot.updatedAt = updatedAt; pivot.clock = clock;
        pivot.InitializeModelLifecycle();
        if (MorphType is not null) pivot.SetMorphScope(MorphType, MorphDiscriminator!);
        return pivot;
    }

    protected override DateTimeOffset FreshTimestamp() => clock.GetUtcNow();
}
