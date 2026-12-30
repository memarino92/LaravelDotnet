using System.Text.Json;
using System.Text.Json.Serialization;

namespace LaravelDotnet.Database.Eloquent;

public sealed class ModelJsonConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeof(Model).IsAssignableFrom(typeToConvert);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(ModelJsonConverter<>).MakeGenericType(typeToConvert))!;

    private sealed class ModelJsonConverter<T> : JsonConverter<T> where T : Model
    {
        public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException("Hydrate models explicitly from attributes to apply mass-assignment rules.");

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value.ToDictionary(), options);
    }
}
