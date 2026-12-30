using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Validation;

public sealed class ValidationException : InvalidOperationException
{
    private readonly Dictionary<string, string[]> errors;
    public int Status { get; private set; } = 422;
    public string ErrorBag { get; private set; }
    public string? RedirectTo { get; private set; }
    public IResult? Response { get; }
    public Dictionary<string, string[]> Errors => errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal);

    public ValidationException(MessageBag messages, IResult? response = null, string errorBag = "default")
        : base(Summarize(messages))
    {
        errors = messages.ToDictionary();
        Response = response;
        ErrorBag = errorBag;
    }

    public static ValidationException WithMessages(IReadOnlyDictionary<string, string[]> messages) => new(new MessageBag(messages));
    public static ValidationException WithMessages(IReadOnlyDictionary<string, string> messages) =>
        WithMessages(messages.ToDictionary(pair => pair.Key, pair => new[] { pair.Value }, StringComparer.Ordinal));

    public ValidationException WithStatus(int status)
    {
        if (status is < 100 or > 599) throw new ArgumentOutOfRangeException(nameof(status));
        Status = status;
        return this;
    }

    public ValidationException WithErrorBag(string errorBag)
    {
        ArgumentNullException.ThrowIfNull(errorBag);
        ErrorBag = errorBag;
        return this;
    }

    public ValidationException WithRedirectTo(string destination)
    {
        ArgumentException.ThrowIfNullOrEmpty(destination);
        RedirectTo = destination;
        return this;
    }

    public ValidationErrorResponse ToResponse() => new(Message, Errors);

    private static string Summarize(MessageBag messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return ValidationErrorResponse.FromMessages(messages).Message;
    }
}
