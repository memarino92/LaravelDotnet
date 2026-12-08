namespace LaravelDotnet.Support;

/// <summary>Supplies an item's Laravel array representation when a collection is exported.</summary>
public interface IArrayable
{
    object? ToArrayValue();
}
