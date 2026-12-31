namespace LaravelDotnet.Queue;

public abstract partial class Queueable
{
    public string? ChainConnection { get; set; }
    public string? ChainQueue { get; set; }
    public string? MessageGroup { get; set; }
    public Delegate? Deduplicator { get; set; }
    public string DebounceOwner { get; set; } = "";
    public object?[] Middleware { get; set; } = [];
    public Queueable AllOnConnection(object? connection)
    { OnConnection(connection); ChainConnection = Connection; return this; }
    public Queueable AllOnQueue(object? queue)
    { OnQueue(queue); ChainQueue = Queue; return this; }
    public Queueable OnGroup(object? group) { MessageGroup = QueueOption.Optional(group); return this; }
    public Queueable WithDeduplicator(Delegate? deduplicator) { Deduplicator = deduplicator; return this; }
    public Queueable WithoutDelay() => WithDelay(0);
    public Queueable Through(object? middleware)
    {
        Middleware = middleware switch { null => [], Array array => array.Cast<object?>().ToArray(), _ => [middleware] };
        return this;
    }
}
