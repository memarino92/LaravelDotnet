using System.Data.Common;
using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Support;

namespace LaravelDotnet.Database.Eloquent;

public partial class Pivot
{
    public Pivot SetPivotKeys(string foreignKey, string relatedKey)
    { ForeignKeyName = foreignKey; RelatedKeyName = relatedKey; return this; }
    protected virtual bool UsesMorphIdentity => MorphType is not null;
    public override object? GetQueueableId()
    {
        if (GetKey() is { } key) return key;
        var identity = ForeignKeyName + ":" + DataString.Read(GetAttribute(ForeignKeyName), false) + ":" + RelatedKeyName + ":" + DataString.Read(GetAttribute(RelatedKeyName), false);
        return !UsesMorphIdentity ? identity : identity + ":" + MorphType + ":" + MorphDiscriminator;
    }
    public override IModelRestorationQuery NewQueryForRestoration(DbConnection connection, IReadOnlyList<object?> ids)
    {
        if (ids.Count == 0 || ids[0] is not string first || !first.Contains(':')) return base.NewQueryForRestoration(connection, ids);
        try { return (IModelRestorationQuery)typeof(Pivot).GetMethod(nameof(CompositeQuery), BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(GetType()).Invoke(null, [connection, ids])!; }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
    private static IModelRestorationQuery CompositeQuery<T>(DbConnection connection, IReadOnlyList<object?> ids) where T : Pivot, new()
    {
        var query = new ModelQuery<T>(connection).WithoutGlobalScopes().WithTrashed();
        foreach (var id in ids)
        {
            var parts = (DataString.Read(id, false) ?? "").Split(':');
            if (parts.Length is not (4 or 6)) throw new InvalidOperationException("A pivot queue identity must contain two or three column/value pairs.");
            query.QueryBuilder.OrWhere(nested => { for (var index = 0; index < parts.Length; index += 2) nested.Where(parts[index], parts[index + 1]); });
        }
        return new ModelRestorationQuery<T>(query);
    }
}
