namespace LaravelDotnet.Database.Eloquent;

public partial class BelongsToManyRelation<T> where T : Model, new()
{
    public void AttachOrFail(object? id, IReadOnlyDictionary<string, object?>? attributes = null, bool touch = true) =>
        MutateInTransaction(relation => { relation.Attach(id, attributes, touch); return true; });

    public void AttachManyOrFail<TId>(IEnumerable<TId> ids, IReadOnlyDictionary<string, object?>? attributes = null, bool touch = true) =>
        MutateInTransaction(relation => { relation.AttachMany(ids, attributes, touch); return true; });

    public int DetachOrFail(bool touch = true) => MutateInTransaction(relation => relation.Detach(touch));

    public int DetachOrFail(object? id, bool touch = true) => MutateInTransaction(relation => relation.Detach(id, touch));

    public int DetachManyOrFail<TId>(IEnumerable<TId> ids, bool touch = true) =>
        MutateInTransaction(relation => relation.DetachMany(ids, touch));

    public int UpdateExistingPivotOrFail(object? id, IReadOnlyDictionary<string, object?> attributes, bool touch = true) =>
        MutateInTransaction(relation => relation.UpdateExistingPivot(id, attributes, touch));

    public PivotChanges SyncOrFail<TId>(IEnumerable<TId> ids, bool detaching = true) =>
        MutateInTransaction(relation => relation.Sync(ids, detaching));

    public PivotChanges SyncWithoutDetachingOrFail<TId>(IEnumerable<TId> ids) => SyncOrFail(ids, detaching: false);

    public PivotChanges SyncRecordsOrFail(IEnumerable<PivotRecord> records, bool detaching = true) =>
        MutateInTransaction(relation => relation.SyncRecords(records, detaching));

    public PivotChanges SyncWithPivotValuesOrFail<TId>(IEnumerable<TId> ids,
        IReadOnlyDictionary<string, object?> attributes, bool detaching = true) =>
        MutateInTransaction(relation => relation.SyncWithPivotValues(ids, attributes, detaching));

    public PivotToggleChanges ToggleOrFail<TId>(IEnumerable<TId> ids, bool touch = true) =>
        MutateInTransaction(relation => relation.Toggle(ids, touch));

    public PivotToggleChanges ToggleRecordsOrFail(IEnumerable<PivotRecord> records, bool touch = true) =>
        MutateInTransaction(relation => relation.ToggleRecords(records, touch));

    private TResult MutateInTransaction<TResult>(Func<BelongsToManyRelation<T>, TResult> action) =>
        DatabaseTransactions.Execute(connection, transaction,
            active => action((BelongsToManyRelation<T>)CloneForTransaction(active)));
}
