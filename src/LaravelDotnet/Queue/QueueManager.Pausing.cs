using System.Globalization;
using LaravelDotnet.Cache;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

public sealed partial class QueueManager
{
    private const string GlobalPauseKey = "illuminate:queues:paused";
    private CacheRepository PauseCache => (services.GetService(typeof(CacheStoreRegistry)) as CacheStoreRegistry)?.Store()
        ?? throw new InvalidOperationException("Queue pausing requires a CacheStoreRegistry.");
    public void Pause(object connection, object queue)
    {
        var name = QueueOption.Required(connection); var selected = QueueOption.Required(queue);
        PauseCache.Put(PauseKey(name, selected), true); events?.DispatchEvent(new Events.QueuePaused(name, selected));
    }
    public void PauseFor(object connection, object queue, object? ttl)
    {
        var name = QueueOption.Required(connection); var selected = QueueOption.Required(queue); var cache = PauseCache; var key = PauseKey(name, selected);
        switch (ttl)
        {
            case DateTimeOffset deadline: cache.PutUntil(key, true, deadline); break;
            case DateTime deadline: cache.PutUntil(key, true, new DateTimeOffset(deadline)); break;
            case TimeSpan interval: cache.Put(key, true, TimeSpan.FromSeconds(Math.Ceiling(interval.TotalSeconds))); break;
            case null: cache.Put(key, true); break;
            default: cache.Put(key, true, TimeSpan.FromSeconds(Math.Max(0, Math.Truncate(Convert.ToDouble(ttl, CultureInfo.InvariantCulture))))); break;
        }
        events?.DispatchEvent(new Events.QueuePaused(name, selected, ttl));
    }
    public void PauseAll() { PauseCache.Put(GlobalPauseKey, true); events?.DispatchEvent(new Events.QueuesPaused()); }
    public void Resume(object connection, object queue)
    {
        var name = QueueOption.Required(connection); var selected = QueueOption.Required(queue);
        PauseCache.Forget(PauseKey(name, selected)); events?.DispatchEvent(new Events.QueueResumed(name, selected));
    }
    public void ResumeAll() { PauseCache.Forget(GlobalPauseKey); events?.DispatchEvent(new Events.QueuesResumed()); }
    public bool IsPaused(object connection, object queue)
    {
        var cache = PauseCache;
        return Arr.Truthy(cache.Get(GlobalPauseKey)) || Arr.Truthy(cache.Get(PauseKey(QueueOption.Required(connection), QueueOption.Required(queue))));
    }
    public IReadOnlyList<string> GetPausedQueues(object connection, IEnumerable<string> queues)
    {
        var requested = queues.ToArray(); var cache = PauseCache;
        if (Arr.Truthy(cache.Get(GlobalPauseKey))) return requested;
        var name = QueueOption.Required(connection); var states = cache.Many(requested.Select(queue => PauseKey(name, queue)));
        return requested.Where(queue => Arr.Truthy(states.GetValueOrDefault(PauseKey(name, queue)))).ToArray();
    }
    public (string Connection, string Queue) ParseQueue(string argument)
    {
        var colon = argument.IndexOf(':'); var name = colon < 0 ? GetDefaultDriver() : argument[..colon]; var queue = colon < 0 ? argument : argument[(colon + 1)..];
        return (name, Arr.Truthy(queue) ? queue : "default");
    }
    private static string PauseKey(string connection, string queue) => $"illuminate:queue:paused:{connection}:{queue}";
}
