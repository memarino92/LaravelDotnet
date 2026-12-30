using System.Data.Common;
using LaravelDotnet.Events;

namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    private QueryState queryState = new();

    private sealed class QueryState
    {
        public SqliteQueryBuilder Builder = null!;
        public EventDispatcher? Events;
        public bool SkipEagerLoads;
        public string[]? OneOfManyGroups;
        public bool IsOneOfMany;
        public string? OneOfManyAlias;
        public int nextRelationshipScope;
        public Dictionary<string, EagerLoad> eagerLoads = new(StringComparer.Ordinal);
        public bool softDeleteScopeRemoved;
        public string? eagerGroupColumn;
        public bool deferNestedEagerLoads;
        public int quietCreationDepth;
        public Dictionary<string, Action<ModelQuery<T>>> eagerRecipes = new(StringComparer.Ordinal);
        public List<Action<ModelQuery<T>>> onCloneCallbacks = [];
        public Dictionary<string, string> queryCasts = new(StringComparer.Ordinal);
        public HashSet<string> aggregateAliases = new(StringComparer.Ordinal);
        public Func<ModelQuery<T>, int>? onDelete;
        public Dictionary<string, object?> pendingAttributes = new(StringComparer.Ordinal);
        public QueryState Copy() => (QueryState)MemberwiseClone();
    }

    protected ModelQuery(ModelQuery<T> source)
    {
        connection = source.connection;
        transaction = source.transaction;
        modelTable = source.modelTable;
        tableQualifier = source.tableQualifier;
        scopePath = source.scopePath;
        queryState = source.queryState;
    }
}
