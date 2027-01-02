namespace LaravelDotnet.ConsoleSupport;

public partial class Command
{
    public async ValueTask<bool> ConfirmAsync(string question, bool fallback = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (!cancellationToken.CanBeCanceled) cancellationToken = invocationToken;
        cancellationToken.ThrowIfCancellationRequested();
        if (!input.IsInteractive) return fallback;
        Output.Write(question + " ");
        var answer = await Reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (answer is null) { input.IsInteractive = false; return fallback; }
        answer = answer.Trim(' ', '\t', '\n', '\r', '\0', '\v');
        return answer.Length == 0 ? fallback : answer[0] is 'y' or 'Y';
    }
}
