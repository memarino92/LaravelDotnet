namespace LaravelDotnet.Routing;

/// <summary>Supplies a model's scalar key for URL generation.</summary>
public interface IUrlRoutable
{
    /// <param name="bindingField">The field in a placeholder such as {post:slug}, or null for the model's default key.</param>
    object? GetRouteKey(string? bindingField = null);
}
