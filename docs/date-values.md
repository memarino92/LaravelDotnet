# Date values

`Stringable.ToDate(format: null, timezone: null)` and `UriQueryString.Date(key, format, timezone)` create immutable CLR `DateTimeOffset` values. The query accessor returns null for missing or empty scalar values. Nonempty malformed dates, formats or timezones throw `FormatException`.

```csharp
var date = Str.Of("20-01-01 13:30:25").ToDate(timezone: "America/Santiago");
// 2020-01-01 13:30:25 -03:00
var epoch = Str.Of("1577896225").ToDate("U");
var query = UriValue.Of("/?created=2020-01-01").Query();
query.Date("created");
query.Date("missing"); // null
```

`Date.Parse(value, format, timezone)` exposes the shared creation engine directly; its byte-span overload preserves raw input boundaries. `Date.CreateFromFormat(format, value, timezone)` selects formatted creation explicitly. A null/empty unformatted value means now. Input strings are interpreted as calendar values, clock-only values, Unix timestamps prefixed by `@`, explicit-offset values or supported English relative expressions. These include day/weekday words, next/last/this weeks, first/last month days, combined calendar/relative values and sequences of year/month/week/day/hour/minute/second changes. Calendar overflow and two-digit years follow the reference cases. Formatting accepts the shared parser's PHP numeric/textual calendar and timezone fields, escaped literals, `!`/`|` resets, `+` trailing-data allowance, meridians, fractional seconds and Unix seconds. Partial formats inherit unspecified current fields; specifying a time clears unspecified clock fields. Free-form parsing recognizes military timezone letters, abbreviations and PHP's whitespace rules.

Timezone arguments accept names, fixed offsets, numeric hours, `TimeZoneInfo`, or enums with string backing names. The default is UTC. Named timezone history comes from the embedded tzdb 2026.6 transition table, including aliases, historical offsets, DST gaps/overlaps and final recurring rules. The Gregorian 400-year cycle extends final rules beyond the table's 2500 boundary. This avoids platform differences such as Windows treating Kathmandu's 1970 offset as its modern offset. A synthetic `TimeZoneInfo` with an unrecognized database ID uses its own rules.

`Date.SetTimeProvider(provider)` and `Date.SetTimeZone(zone)` return the previous setting; passing null restores the system clock or UTC default. Settings are local to the .NET execution flow, inherited by child flows and isolated when changed there. Restore previous settings in `finally` when establishing a scope. An explicit provider acts as the reference clock for date creation, including Carbon's frozen-clock partial-format behavior. Created values have microsecond precision; receivers remain unchanged.

The CLR representation supports years 1–9999 and whole-minute UTC offsets within ±14 hours. PHP values outside those bounds, including historical offsets containing seconds, throw `FormatException`. This creation API does not expose Carbon's complete mutable date-method surface. [Interval values](interval-values.md) retain calendar components separately from dates.

`date-values` replays the complete original `testToDate`, `testToDateThrowsException` and URI `test_date_method` methods, plus date/format/timezone/byte/relative/DST matrices. It freezes the PHP clock explicitly and checks installed Carbon source hashes. `date-timezones` reproducibly generates the embedded transitions using the pinned PHP and tzdb versions. CLR checks cover immutable values, microseconds, missing fields and concurrent clock/timezone scopes. Regenerate or verify with `./tools/fixtures.ps1 -Suite <name> -Php <pinned-php> [-Check]`.

Date creation uses the existing managed validation calendar parser and retains [Carbon's MIT notice](../LICENSE.carbon.md). The reference PHP runtime is required only for regenerating observations.
