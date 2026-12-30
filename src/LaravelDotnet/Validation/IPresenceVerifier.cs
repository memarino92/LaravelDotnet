namespace LaravelDotnet.Validation;

/// <summary>Counts database values for existence and uniqueness validation.</summary>
public interface IPresenceVerifier
{
    long GetCount(string collection, string column, object? value, object? excludeId = null, string? idColumn = null,
        IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null);

    long GetMultiCount<T>(string collection, string column, IEnumerable<T> values,
        IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null);
}
