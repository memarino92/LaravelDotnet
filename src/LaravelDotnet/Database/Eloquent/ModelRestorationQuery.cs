using System.Data.Common;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace LaravelDotnet.Database.Eloquent;

public interface IModelRestorationQuery { IReadOnlyList<Model> Get(); }

public sealed class ModelRestorationQuery<T>(ModelQuery<T> query) : IModelRestorationQuery where T : Model, new()
{
    public IReadOnlyList<Model> Get() => query.Get();
}

public abstract partial class Model
{
    public virtual IModelRestorationQuery NewQueryForRestoration(DbConnection connection, IReadOnlyList<object?> ids)
    {
        try { return (IModelRestorationQuery)typeof(Model).GetMethod(nameof(CreateRestorationQuery), BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(GetType()).Invoke(null, [connection, ids])!; }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
    private static IModelRestorationQuery CreateRestorationQuery<T>(DbConnection connection, IReadOnlyList<object?> ids) where T : Model, new()
    {
        var query = new ModelQuery<T>(connection).WithoutGlobalScopes().WithTrashed();
        query.QueryBuilder.WhereIn(new T().KeyName, ids);
        return new ModelRestorationQuery<T>(query);
    }
}
