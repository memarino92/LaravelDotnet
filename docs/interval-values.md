# Interval values

`UriQueryString.Interval(key, unit: null)` returns a nullable immutable `CalendarInterval`. Missing or empty scalar query values return null before unit validation. With no unit, values follow Carbon's interval creation rules; with a unit, the accessor uses PHP numeric conversion and the reference's ten-decimal formatting before parsing the interval.

```csharp
var query = UriValue.Of("/?duration=P1Y2M3DT4H5M6S&ttl=90").Query();
var duration = query.Interval("duration")!;
duration.Years;   // 1
duration.Months;  // 2
duration.Days;    // 3
query.Interval("ttl", IntervalUnit.Minute)!.Minutes; // 90

var shortWait = CalendarInterval.Make("1.5 hours")!;
shortWait.Hours;   // 1
shortWait.Minutes; // 30
shortWait.ToTimeSpan(); // 01:30:00
```

Components are signed `long` values: `Years`, `Months`, `Days`, `Hours`, `Minutes`, `Seconds` and `Microseconds`, plus the `Invert` flag. Values retain their components rather than automatically normalizing them: 90 minutes stays 90 minutes, and a calendar month stays a month. `Weeks` and `Milliseconds` derive from day and microsecond components. Records support independent `with` copies. `IsEmpty` checks all components.

`CalendarInterval.Make` follows Carbon's nullable creation behavior for ISO duration strings, numeric-unit definitions, bare unit names and supported relative interval expressions. It also accepts another interval, a `TimeSpan`, or an `IntervalUnit`; non-interval objects and null produce null. An interval copy is independent, and `TimeSpan` interop retains microsecond precision. Invalid string definitions throw `FormatException`, including an explicitly empty string. Relative expressions with no resulting calendar components can return null. The query accessor handles its own empty-field check before calling `Make`.

`FromString` exposes Carbon's numeric-unit parser directly. It accepts common abbreviations such as `h`, `mo`, `yrs`, `ms` and `µs`; text without numeric parts produces a zero interval. `Make` performs its own grammar selection, so its acceptance differs from `FromString`. Both APIs have byte-span overloads for PHP's byte-oriented matching. CLR strings are encoded as UTF-8.

`FromNumber(value, IntervalUnit)` formats a numeric value with ten decimal places and creates an interval. Units include microseconds through millennia; query arguments also accept case-insensitive singular/plural unit names. Unknown query units throw `ArgumentException`. Fractional weeks/days/hours/minutes/seconds cascade into smaller components, while fractional calendar years/months are discarded according to the reference behavior. Rounding, signed components, negative week/day assignment order and large numeric coercions follow the pinned observations.

`ToTimeSpan()` is an explicit fixed-duration conversion. Years or months require a reference date and cause `InvalidOperationException`. Days convert as 24-hour duration days; this method does not apply a calendar interval across a timezone transition. Overflow throws `OverflowException`. The type supplies interval components and creation, rather than Carbon's complete mutable interval method surface.

The `interval-values` suite replays Laravel's complete original `test_interval_method`, then checks query and direct creation through pinned Carbon 3.17.0. Matrices include all units, fractional values, aliases, negative fields, ISO durations, binary separators and large components. CLR checks cover independent copies, explicit duration conversion and empty fields. Regenerate or verify with `./tools/fixtures.ps1 -Suite interval-values -Php <pinned-php> [-Check]`. The package includes [Carbon's MIT notice](../LICENSE.carbon.md).

`Fluent.Interval(path, unit: null)` reads a dot-path field and shares the query accessor's empty-field and unit conversion rules. Without a unit it copies existing `CalendarInterval` values or parses interval strings. With a unit it applies PHP numeric conversion (including boolean and array values) before constructing components. The `fluent-temporal` fixture includes the complete original Fluent interval method and additional native value cases. As with Fluent dates, native non-stringable date objects fail the scalar emptiness check.
