using LaravelDotnet.Support;

namespace LaravelDotnet.Database.Eloquent;

/// <summary>A model that generates UUIDv7 identifiers by default.</summary>
public abstract class UuidModel : UniqueStringIdModel
{
    public override string NewUniqueId() => Guid.CreateVersion7().ToString();
    protected override bool IsValidUniqueId(object? value) => Str.IsUuid(value);
}
