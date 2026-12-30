using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class HasOneOrManyThroughRelation<T, TThrough> : ModelRelationQuery<T>
    where T : Model, new() where TThrough : Model, new()
{
    private readonly string relatedTable;
    private readonly string throughAlias;
    private sealed class ThroughQueryState
    {
        public bool IncludeTrashedParents;
        public ThroughQueryState Copy() => (ThroughQueryState)MemberwiseClone();
    }
    private ThroughQueryState throughState = new();
    private bool includeTrashedParents { get => throughState.IncludeTrashedParents; set => throughState.IncludeTrashedParents = value; }
    public Model Parent { get; }
    public TThrough ThroughParent { get; } = new();
    public string FirstKey { get; }
    public string SecondKey { get; }
    public string LocalKey { get; }
    public string SecondLocalKey { get; }
    internal string QualifiedFirstKey => throughAlias + "." + FirstKey;

    protected HasOneOrManyThroughRelation(Model parent, DbConnection connection, string? firstKey, string? secondKey,
        string? localKey, string? secondLocalKey, DbTransaction? transaction, bool constrainParent,
        string? queryAlias = null, string scopePath = "r", string? outerQualifier = null) : base(connection, transaction, queryAlias, scopePath)
    {
        Parent = parent;
        FirstKey = firstKey ?? parent.GetForeignKey();
        SecondKey = secondKey ?? ThroughParent.GetForeignKey();
        LocalKey = localKey ?? parent.KeyName;
        SecondLocalKey = secondLocalKey ?? ThroughParent.KeyName;
        relatedTable = QueryTable;
        throughAlias = relatedTable == ThroughParent.Table || outerQualifier == ThroughParent.Table
            ? "laravel_through_" + scopePath : ThroughParent.Table;
        JoinThroughParent();
        QueryBuilder.Select(relatedTable + ".*");
        if (constrainParent)
            QueryBuilder.Where(QualifiedFirstKey, parent.GetAttribute(LocalKey)).WhereNotNull(QualifiedFirstKey);
        EnsureThroughKey();
        EventDispatcher = parent.EventDispatcher;
    }

    protected HasOneOrManyThroughRelation(HasOneOrManyThroughRelation<T, TThrough> source) : base(source)
    {
        Parent = source.Parent;
        ThroughParent = source.ThroughParent;
        FirstKey = source.FirstKey;
        SecondKey = source.SecondKey;
        LocalKey = source.LocalKey;
        SecondLocalKey = source.SecondLocalKey;
        relatedTable = source.relatedTable;
        throughAlias = source.throughAlias;
        throughState = source.throughState;
        QueryBuilder.ClearJoins();
        JoinThroughParent();
    }

    private void JoinThroughParent()
    {
        var joinedTable = throughAlias == ThroughParent.Table ? ThroughParent.Table : ThroughParent.Table + " as " + throughAlias;
        QueryBuilder.Join(joinedTable, throughAlias + "." + SecondLocalKey, relatedTable + "." + SecondKey);
    }

    protected override void CopyCloneState()
    {
        base.CopyCloneState();
        throughState = throughState.Copy();
    }

    public virtual HasOneOrManyThroughRelation<T, TThrough> One() => this;

    internal void EnsureThroughKey() => QueryBuilder.AddSelect(QualifiedFirstKey + " as laravel_through_key");
    protected override void PrepareForRead()
    {
        base.PrepareForRead();
        EnsureThroughKey();
    }

    public HasOneOrManyThroughRelation<T, TThrough> WithTrashedParents(bool include = true)
    { includeTrashedParents = include; return this; }

    protected override void ApplyScopes()
    {
        base.ApplyScopes();
        QueryBuilder.SetModelNullScope(ThroughParent.UsesSoftDeletes && !includeTrashedParents
            ? throughAlias + "." + ThroughParent.DeletedAtColumn : null, scopeName: "through");
    }

    protected override string QualifyColumn(string column) => relatedTable + "." + column;
}
