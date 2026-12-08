namespace LaravelDotnet.Support;

/// <summary>Supplies the value used to represent an item in JSON.</summary>
public interface IJsonSerializable
{
    object? JsonSerialize();
}
