using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>A deliberate command failure rendered by the command execution boundary.</summary>
public class ManuallyFailedException : Exception
{
    public ManuallyFailedException() : base("") { }
    public ManuallyFailedException(string? message) : base(message??"") { }
    public ManuallyFailedException(string? message,Exception? innerException) : base(message??"",innerException) { }
}

public partial class Command
{
    [DoesNotReturn]
    public void Fail(object? exception=null)
    {
        var failure=exception switch {
            null=>new ManuallyFailedException("Command failed manually."),
            Exception original=>original,
            _=>new ManuallyFailedException(ConsoleTextValue.Read(exception,"Command failure must be a message, exception or null.",nameof(exception)))
        };
        ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
