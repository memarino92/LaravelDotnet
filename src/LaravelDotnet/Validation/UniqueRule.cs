using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed class UniqueRule(string table, string? column = null) : DatabaseValidationRule<UniqueRule>(table, column, unique: true)
{
    private object? ignored;
    private string idColumn = "id";
    protected override object? IgnoredId => ignored;
    protected override string IgnoredColumn => idColumn;

    public UniqueRule Ignore(object? id, string? idColumn = null)
    {
        if (id is Model model) return IgnoreModel(model, idColumn);
        ignored = Arr.Copy(id); this.idColumn = idColumn ?? "id"; return this;
    }

    public UniqueRule IgnoreModel(Model model, string? idColumn = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        this.idColumn = idColumn ?? model.KeyName;
        ignored = Arr.Copy(model.GetAttribute(this.idColumn)); return this;
    }

    public static UniqueRule ForModel<T>(string? column = null, string? connectionName = null) where T : Model, new() =>
        new UniqueRule(new T().Table, column).PreserveQualifiedTable().OnConnection(connectionName);
}
