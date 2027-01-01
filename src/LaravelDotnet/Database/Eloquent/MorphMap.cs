using System.Data.Common;
using LaravelDotnet.Events;

namespace LaravelDotnet.Database.Eloquent;

public sealed class MorphMap
{
    private readonly object sync = new();
    private readonly Dictionary<string, Registration> registrations = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, string> discriminators = [];

    public MorphMap Register<T>(string? discriminator = null, Action<ModelQuery<T>>? configure = null) where T : Model, new()
    {
        discriminator ??= new T().MorphClass;
        ArgumentException.ThrowIfNullOrEmpty(discriminator);
        var registration = new Registration(discriminator, typeof(T), new T().KeyName, () => new T(),
            (connection, transaction, ids, ownerKey, events, trashed, constraint, skipEagerLoads) =>
            {
                var query = new ModelQuery<T>(connection, transaction) { EventDispatcher = events };
                query.QueryBuilder.WhereIn(ownerKey, ids);
                configure?.Invoke(query);
                constraint?.Invoke(query);
                if (trashed == 1) query.WithTrashed();
                else if (trashed == 2) query.OnlyTrashed();
                else if (trashed == 0) query.WithoutTrashed();
                query.SkipEagerLoads = skipEagerLoads;
                return query.Get();
            }, (connection, transaction, alias, path, events, trashed, constraint) =>
            {
                var query = new ModelQuery<T>(connection, transaction, alias, path) { EventDispatcher = events };
                configure?.Invoke(query);
                constraint?.Invoke(query);
                if (trashed == 1) query.WithTrashed();
                else if (trashed == 2) query.OnlyTrashed();
                else if (trashed == 0) query.WithoutTrashed();
                query.ApplySubqueryScopes();
                return query.QueryBuilder;
            }, (connection, transaction, models, events, constraint) =>
            {
                var query = new ModelQuery<T>(connection, transaction) { EventDispatcher = events };
                configure?.Invoke(query);
                constraint?.Invoke(query);
                query.LoadMissing(models.Cast<T>().ToArray());
            });
        lock (sync)
        {
            if (registrations.ContainsKey(discriminator) || discriminators.ContainsKey(typeof(T)))
                throw new InvalidOperationException("A morph discriminator and model type can each be registered only once.");
            registrations.Add(discriminator, registration);
            discriminators.Add(typeof(T), discriminator);
        }
        return this;
    }

    public string? GetMorphAlias(Type modelType)
    {
        ArgumentNullException.ThrowIfNull(modelType);
        lock (sync) return discriminators.GetValueOrDefault(modelType);
    }
    public Type? GetMorphedModel(string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);
        lock (sync) return registrations.GetValueOrDefault(alias)?.ModelType;
    }

    internal Registration Resolve(string discriminator)
    {
        lock (sync) return registrations.TryGetValue(discriminator, out var registration) ? registration
            : throw new InvalidOperationException($"Morph discriminator [{discriminator}] is not registered.");
    }

    internal Registration Resolve(Model model)
    {
        lock (sync) return discriminators.TryGetValue(model.GetType(), out var discriminator) ? registrations[discriminator]
            : throw new InvalidOperationException($"Morph model [{model.GetType().FullName}] is not registered.");
    }

    internal IReadOnlyList<Registration> Registrations()
    { lock (sync) return registrations.Values.ToArray(); }

    internal sealed record Registration(string Discriminator, Type ModelType, string OwnerKey, Func<Model> NewModel,
        Func<DbConnection, DbTransaction?, IEnumerable<object?>, string, EventDispatcher?, int?, Action<object>?, bool, IReadOnlyList<Model>> Fetch,
        Func<DbConnection, DbTransaction?, string?, string, EventDispatcher?, int?, Action<object>?, SqliteQueryBuilder> BuildQuery,
        Action<DbConnection, DbTransaction?, IReadOnlyList<Model>, EventDispatcher?, Action<object>?> LoadMissing);
}
