namespace LaravelDotnet.Database.Eloquent;

public sealed class Pivot : Model
{
    private string? table;
    private string? createdAt;
    private string? updatedAt;
    private TimeProvider clock = TimeProvider.System;
    public string ForeignKeyName { get; private set; } = "";
    public string RelatedKeyName { get; private set; } = "";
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
        if (GetAttributes().ContainsKey(KeyName)) return base.SetKeysForSaveQuery(query);
        var foreign = GetOriginal(ForeignKeyName, GetAttribute(ForeignKeyName));
        var related = GetOriginal(RelatedKeyName, GetAttribute(RelatedKeyName));
        if (foreign is null || related is null) throw new InvalidOperationException("Persisting a pivot requires both keys.");
        return query.Where(ForeignKeyName, foreign).Where(RelatedKeyName, related);
    }

    protected override Model NewInstanceForHydration() => FromRow(Table, ForeignKeyName, RelatedKeyName,
        new Dictionary<string, object?>(), createdAt, updatedAt, clock);

    protected override DateTimeOffset FreshTimestamp() => clock.GetUtcNow();
}
