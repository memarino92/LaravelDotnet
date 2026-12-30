using LaravelDotnet.Database.Eloquent;

namespace LaravelDotnet.Validation;

public sealed class ExistsRule(string table, string? column = null) : DatabaseValidationRule<ExistsRule>(table, column, unique: false)
{
    public static ExistsRule ForModel<T>(string? column = null, string? connectionName = null) where T : Model, new() =>
        new ExistsRule(new T().Table, column).PreserveQualifiedTable().OnConnection(connectionName);
}
