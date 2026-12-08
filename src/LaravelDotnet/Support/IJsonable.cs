using System.Text.Json;

namespace LaravelDotnet.Support;

/// <summary>Supplies encoded JSON for use as a collection input or row.</summary>
public interface IJsonable
{
    string ToJson(JsonSerializerOptions? options = null);
}
