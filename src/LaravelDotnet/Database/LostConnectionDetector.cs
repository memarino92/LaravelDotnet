namespace LaravelDotnet.Database;

public sealed partial class LostConnectionDetector(Func<Exception, bool>? detectUsing = null)
{
    public void DetectUsing(Func<Exception, bool>? callback) => detectUsing = callback;
    public bool CausedByLostConnection(Exception error)
    { ArgumentNullException.ThrowIfNull(error); return detectUsing?.Invoke(error) == true || Patterns.Any(pattern => error.Message.Contains(pattern, StringComparison.Ordinal)); }
}
