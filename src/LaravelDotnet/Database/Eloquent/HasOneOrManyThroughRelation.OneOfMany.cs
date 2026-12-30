namespace LaravelDotnet.Database.Eloquent;

public abstract partial class HasOneOrManyThroughRelation<T, TThrough>
    where T : Model, new() where TThrough : Model, new()
{
    protected override IReadOnlyList<string> GetOneOfManyGroups() => [FirstKey];

    protected override ModelQuery<T> NewOneOfManyCandidate() =>
        new HasManyThroughRelation<T, TThrough>(Parent, QueryConnection, FirstKey, SecondKey, LocalKey,
            SecondLocalKey, QueryTransaction, constrainParent: false).WithTrashedParents(includeTrashedParents);

    protected override string QualifyOneOfManyGroup(ModelQuery<T> query, string group) =>
        query is HasOneOrManyThroughRelation<T, TThrough> relation ? relation.QualifiedFirstKey
            : base.QualifyOneOfManyGroup(query, group);
}
