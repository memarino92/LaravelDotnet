using System.Text.Json.Serialization;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed record ValidationErrorResponse(
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("errors")] Dictionary<string, string[]> Errors)
{
    public static ValidationErrorResponse FromMessages(MessageBag errors)
    {
        var summary = errors.Count switch
        {
            0 => "The given data was invalid.",
            1 => errors.First(),
            2 => $"{errors.First()} (and 1 more error)",
            var count => $"{errors.First()} (and {count - 1} more errors)"
        };
        return new(summary, errors.ToDictionary());
    }
}
