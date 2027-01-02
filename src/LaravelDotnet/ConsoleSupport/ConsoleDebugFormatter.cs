namespace LaravelDotnet.ConsoleSupport;

/// <summary>Formats caller-supplied process/session events as console markup.</summary>
public sealed class ConsoleDebugFormatter
{
    public const string Name = "debug_formatter";
    private static readonly string[] Colors = ["black", "red", "green", "yellow", "blue", "magenta", "cyan", "white", "default"];
    private readonly Dictionary<string, Session> sessions = new(StringComparer.Ordinal);
    private int nextColor;
    private sealed class Session(int color)
    {
        public int Color { get; } = color;
        public bool Out { get; set; }
        public bool Error { get; set; }
    }
    public string Start(string id, string message, string prefix = "RUN")
    {
        ArgumentNullException.ThrowIfNull(id); ArgumentNullException.ThrowIfNull(message); ArgumentNullException.ThrowIfNull(prefix);
        var session = new Session(nextColor); sessions[id] = session; nextColor = (nextColor + 1) % Colors.Length;
        return $"{Border(session)}<bg=blue;fg=white> {prefix} </> <fg=blue>{message}</>\n";
    }
    public string Progress(string id, string buffer, bool error = false, string prefix = "OUT", string errorPrefix = "ERR")
    {
        ArgumentNullException.ThrowIfNull(buffer); ArgumentNullException.ThrowIfNull(prefix); ArgumentNullException.ThrowIfNull(errorPrefix);
        var session = Get(id); var color = error ? "red" : "green"; var label = error ? errorPrefix : prefix;
        var switching = error ? session.Out : session.Error; var result = switching ? "\n" : "";
        var marker = $"{Border(session)}<bg={color};fg=white> {label} </> ";
        if (error) { session.Out = false; if (!session.Error) result += marker; session.Error = true; }
        else { session.Error = false; if (!session.Out) result += marker; session.Out = true; }
        return result + buffer.Replace("\n", "\n" + marker, StringComparison.Ordinal);
    }
    public string Stop(string id, string message, bool successful, string prefix = "RES")
    {
        ArgumentNullException.ThrowIfNull(message); ArgumentNullException.ThrowIfNull(prefix); var session = Get(id);
        var trailing = session.Out || session.Error ? "\n" : ""; var color = successful ? "green" : "red";
        var result = $"{trailing}{Border(session)}<bg={color};fg=white> {prefix} </> <fg={color}>{message}</>\n";
        if (!successful) { session.Out = false; session.Error = false; }
        return result;
    }
    private Session Get(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return sessions.TryGetValue(id, out var session) ? session : throw new InvalidOperationException($"Debug formatting session \"{id}\" has not been started.");
    }
    private static string Border(Session session) => $"<bg={Colors[session.Color]}> </>";
    internal void Forget(string id) => sessions.Remove(id);
}
