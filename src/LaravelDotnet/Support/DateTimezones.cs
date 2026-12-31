using System.Text.Json;

namespace LaravelDotnet.Support;

internal static class DateTimezones
{
    private static readonly Lazy<Dictionary<string, long[][]>> Zones = new(Load);
    private static Dictionary<string, long[][]> Load()
    {
        using var stream = typeof(DateTimezones).Assembly.GetManifestResourceStream("LaravelDotnet.Support.DateTimezones")!;
        using var data = JsonDocument.Parse(stream);
        return new(data.RootElement.GetProperty("zones").Deserialize<Dictionary<string, long[][]>>()!, StringComparer.OrdinalIgnoreCase);
    }
    internal static bool Contains(string name) => Zones.Value.ContainsKey(name);
    private static TimeSpan Offset(DateTimeOffset utc, TimeZoneInfo zone)
    {
        if (!Zones.Value.TryGetValue(zone.Id, out var transitions)) return zone.GetUtcOffset(utc);
        // tzdb's final POSIX rules repeat with the Gregorian calendar's 400-year cycle.
        if (utc.Year >= 2500) utc = utc.AddYears(-(utc.Year - 2100) / 400 * 400);
        var seconds = utc.ToUnixTimeSeconds(); var low = 0; var high = transitions.Length;
        while (low < high) { var middle = low + (high - low) / 2; if (transitions[middle][0] <= seconds) low = middle + 1; else high = middle; }
        return TimeSpan.FromSeconds(transitions[Math.Max(low - 1, 0)][1]);
    }
    internal static DateTimeOffset Convert(DateTimeOffset instant, TimeZoneInfo zone) => instant.ToOffset(Offset(instant, zone));
    internal static DateTimeOffset At(DateTime local, TimeZoneInfo zone)
    {
        var utcLike = new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeSpan.Zero);
        var before = utcLike.Ticks < TimeSpan.TicksPerDay * 2 ? DateTimeOffset.MinValue : utcLike.AddDays(-2);
        var after = utcLike.Ticks > DateTimeOffset.MaxValue.Ticks - TimeSpan.TicksPerDay * 2 ? DateTimeOffset.MaxValue : utcLike.AddDays(2);
        var offsets = new[] { Offset(before, zone), Offset(utcLike, zone), Offset(after, zone) }.Distinct().ToArray();
        var valid = offsets.Where(offset => utcLike.Ticks - offset.Ticks >= 0 && utcLike.Ticks - offset.Ticks <= DateTimeOffset.MaxValue.Ticks && Offset(utcLike - offset, zone) == offset).ToArray();
        var guess = Offset(utcLike, zone);
        var selected = valid.Contains(guess) ? guess : valid.Length > 0 ? valid.Max() : offsets.Min();
        return Convert(new DateTimeOffset(local, selected), zone);
    }
}
