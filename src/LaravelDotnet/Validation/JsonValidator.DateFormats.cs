using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    internal static Func<object?, bool> CompileNativeDateFormat(string? arguments) => new DateFormatRule(arguments).PassesNative;
    private sealed class DateFormatRule
    {
        private sealed record Part(char Token, string Text);
        private sealed record Format(string Source, Part[] Parts, Regex Pattern);
        private readonly Format[] formats;
        public static CultureInfo ParsingCulture => CalendarCulture;
        public string[] Formats => formats.Select(format => format.Source).ToArray();
        private static readonly CultureInfo CalendarCulture = CreateCulture();
        private static readonly IReadOnlyDictionary<char, (string Pattern, string Format)> Tokens = new Dictionary<char, (string, string)>
        {
            ['Y'] = ("[0-9]{1,4}", "yyyy"), ['y'] = ("[0-9]{1,2}", "yy"),
            ['X'] = ("[+-]?[0-9]{1,19}", ""), ['x'] = ("[+-]?[0-9]{1,19}", ""),
            ['U'] = ("[+-]?[0-9]+", ""), ['z'] = ("[0-9]{1,3}", ""), ['S'] = ("st|nd|rd|th", ""),
            ['m'] = ("[0-9]{1,2}", "MM"), ['n'] = ("[0-9]{1,2}", "M"),
            ['d'] = ("[0-9]{1,2}", "dd"), ['j'] = ("[0-9]{1,2}", "d"),
            ['H'] = ("[0-9]{1,2}", "HH"), ['G'] = ("[0-9]{1,2}", "H"),
            ['h'] = ("[0-9]{1,2}", "hh"), ['g'] = ("[0-9]{1,2}", "h"),
            ['i'] = ("[0-9]{1,2}", "mm"), ['s'] = ("[0-9]{1,2}", "ss"),
            ['u'] = ("[0-9]{1,6}", "ffffff"), ['v'] = ("[0-9]{1,3}", "fff"),
            ['a'] = ("[aApP][mM]", "tt"), ['A'] = ("[aApP][mM]", "tt"),
            ['M'] = ("[A-Za-z]+", "MMM"), ['F'] = ("[A-Za-z]+", "MMMM"),
            ['D'] = ("[A-Za-z]+", "ddd"), ['l'] = ("[A-Za-z]+", "dddd"),
            ['e'] = ("[A-Za-z0-9/_+:-]+", ""), ['T'] = ("[A-Za-z0-9+:-]+", ""),
            ['O'] = ("[+-][0-9]{4}", ""), ['P'] = ("[+-][0-9]{2}:[0-9]{2}", ""), ['p'] = ("Z|[+-][0-9]{2}:[0-9]{2}", "")
        };

        public DateFormatRule(string? arguments, bool creation = false)
        {
            var choices = arguments is null ? [] : creation ? new[] { arguments } : ParseChoiceFields(arguments);
            if (choices.Length == 0 || !creation && choices.Any(choice => string.IsNullOrEmpty(choice)))
                throw new ArgumentException("Date format validation requires nonempty PHP formats.");
            formats = choices.Select(choice => Compile(choice!, creation)).ToArray();
        }

        private static Format Compile(string source, bool creation)
        {
            if (creation) source = Regex.Replace(source, @"(?<!\\)((?:\\\\)*)c", match => match.Groups[1].Value + @"Y-m-d\TH:i:sP");
            var parts = new List<Part>();
            var pattern = new StringBuilder(@"\A");
            var zones = 0;
            var trailing = false;
            for (var index = 0; index < source.Length; index++)
            {
                var token = source[index];
                if (token == '\\')
                {
                    if (++index == source.Length) throw new ArgumentException("Date format has a trailing escape.");
                    token = source[index];
                    parts.Add(new('\0', token.ToString()));
                    pattern.Append(Regex.Escape(token.ToString()));
                }
                else if (creation && token is '!' or '|' or '+')
                {
                    pattern.Append("(?<p").Append(parts.Count).Append(">)"); parts.Add(new(token, ""));
                    if (token == '+') trailing = true;
                }
                else if (creation && token is ' ' or '\t' or '\r' or '\n' or '\f' or '\v' or '\u00a0' or '\u202f')
                {
                    pattern.Append(@"[ \t\r\n\f\v\u00a0\u202f]*"); parts.Add(new('\0', token.ToString()));
                }
                else if (Tokens.TryGetValue(token, out var entry))
                {
                    if (!creation && token is 'e' or 'T' or 'O' or 'P' or 'p' && ++zones > 1)
                        throw new ArgumentException("A date format may contain one timezone token.");
                    pattern.Append("(?<p").Append(parts.Count).Append('>');
                    // Numeric fields consume their full prefix in timelib and never backtrack into the next field.
                    var numeric = token is 'Y' or 'y' or 'X' or 'x' or 'U' or 'z' or 'm' or 'n' or 'd' or 'j' or
                        'H' or 'G' or 'h' or 'g' or 'i' or 's' or 'u' or 'v' or 'O' or 'P';
                    var creationZone = creation && token is 'e' or 'T' or 'O' or 'P' or 'p';
                    if (creationZone) numeric = false;
                    if (numeric) pattern.Append("(?>");
                    pattern.Append(creationZone ? @"[A-Za-z0-9/_+:-]+" : entry.Pattern);
                    if (numeric) pattern.Append(')');
                    pattern.Append(')');
                    parts.Add(new(token, entry.Format));
                }
                else
                {
                    if (char.IsLetter(token) || token is '!' or '|' or '+' or '*' or '?' or '#')
                        throw new ArgumentException($"Unsupported PHP date-format token [{token}].");
                    parts.Add(new('\0', token.ToString()));
                    pattern.Append(Regex.Escape(token.ToString()));
                }
            }
            if (trailing) pattern.Append(@"[\s\S]*");
            pattern.Append(@"\z");
            return new(source, parts.ToArray(), new Regex(pattern.ToString(), RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1)));
        }

        public bool PassesNative(object? value)
        {
            value = FilePolicy.NativePlain(value);
            return (value is string || NativeNumeric(value)) && PassesText(NativeNumberText(value));
        }
        public bool Passes(JsonElement value) => value.ValueKind is JsonValueKind.String or JsonValueKind.Number && PassesText(ScalarText(value));
        private bool PassesText(string text)
        {
            if (text.Contains('\0')) return false;
            return formats.Any(format => format.Parts is [{ Token: 'U' }]
                ? long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)
                : Matches(format, text, true, out _, out _));
        }

        public ParsedDate? ParseFirst(string text, ValidationRun run)
        {
            if (text.Contains('\0')) return null;
            if (!Matches(formats[0], text, false, out var local, out var zone)) return null;
            if (zone is null) return LocalDate(local, run.TimeZone);
            if (TimezoneRule.TryFixedOffset(zone.Value.Text, out var fixedOffset)) return new(local.Ticks - (long)fixedOffset * TimeSpan.TicksPerSecond);
            if (zone.Value.Token == 'T' && TimezoneRule.AbbreviationOffset(zone.Value.Text) is { } abbreviationOffset)
                return new(local.Ticks - (long)abbreviationOffset * TimeSpan.TicksPerSecond);
            try { return LocalDate(local, TimeZoneInfo.FindSystemTimeZoneById(zone.Value.Text)); }
            catch (TimeZoneNotFoundException) { return null; }
            catch (InvalidTimeZoneException) { return null; }
        }
        public DateTimeOffset? Create(string text, DateTimeOffset now, TimeZoneInfo timezone)
        {
            var basis = formats[0].Parts.Any(part => part.Token is '!' or '|') ? DateTime.UnixEpoch : DateTimezones.Convert(now, timezone).DateTime;
            if (text.Contains('\0') || !Matches(formats[0], text, false, out var local, out var zone, basis)) return null;
            if (zone is not null) timezone = Support.Date.ResolveTimeZone(zone.Value.Text);
            return SupportDateAt(local, timezone);
        }

        private static bool Matches(Format format, string text, bool strict, out DateTime parsed, out (char Token, string Text)? zone, DateTime? basis = null)
        {
            parsed = default;
            zone = null;
            Match match;
            try { match = format.Pattern.Match(text); }
            catch (RegexMatchTimeoutException) { return false; }
            if (!match.Success) return false;
            var captured = format.Parts.Select((part, index) => part.Token == '\0' ? part.Text :
                match.Groups["p" + index.ToString(CultureInfo.InvariantCulture)].Value).ToArray();
            if (!ParseParts(format, captured, out var date, out zone, basis)) return false;
            for (var index = 0; index < format.Parts.Length; index++)
            {
                var token = format.Parts[index].Token;
                if (token is not ('D' or 'l')) continue;
                var names = token == 'D' ? CalendarCulture.DateTimeFormat.AbbreviatedDayNames : CalendarCulture.DateTimeFormat.DayNames;
                var day = Array.FindIndex(names, name => string.Equals(name, captured[index], StringComparison.OrdinalIgnoreCase));
                if (day < 0) return false;
                try { date = date.AddDays((day - (int)date.DayOfWeek + 7) % 7); }
                catch (ArgumentOutOfRangeException) { return false; }
            }
            parsed = date;
            if (!strict) return true;
            var rendered = new StringBuilder();
            for (var index = 0; index < format.Parts.Length; index++)
            {
                var part = format.Parts[index];
                if (part.Token == '\0') { rendered.Append(part.Text); continue; }
                if (part.Token is 'e' or 'T' or 'O' or 'P' or 'p')
                {
                    if (RenderZone(part.Token, date, zone) is not { } displayZone) return false;
                    rendered.Append(displayZone);
                    continue;
                }
                if (part.Token == 'U')
                {
                    if (OffsetSeconds(date, zone) is not { } offset) return false;
                    rendered.Append(new ParsedDate(date.Ticks - (long)offset * TimeSpan.TicksPerSecond).UnixSeconds.ToString(CultureInfo.InvariantCulture));
                }
                else if (part.Token == 'z') rendered.Append((date.DayOfYear - 1).ToString(CultureInfo.InvariantCulture));
                else if (part.Token is 'X' or 'x') rendered.Append((part.Token == 'X' ? "+" : "") + date.Year.ToString("D4", CultureInfo.InvariantCulture));
                else if (part.Token == 'S') rendered.Append(PhpDateFormatter.Format(date, "S"));
                else
                {
                    var output = date.ToString(part.Text.Length == 1 ? "%" + part.Text : part.Text, CalendarCulture);
                    rendered.Append(part.Token == 'a' ? output.ToLowerInvariant() : output);
                }
            }
            return Arr.ValuesEqual(rendered.ToString(), text, strict: false);
        }

        // PHP applies date fields in declaration order; timestamps reset fields and their timezone.
        private static bool ParseParts(Format format, string[] captured, out DateTime parsed, out (char Token, string Text)? zone, DateTime? basis = null)
        {
            parsed = default;
            zone = null;
            var year = 1970; var month = 1; var day = 1; var hour = 0; var minute = 0; var second = 0; var micros = 0;
            if (basis is { } current)
            {
                year = current.Year; month = current.Month; day = current.Day; hour = current.Hour; minute = current.Minute; second = current.Second; micros = (int)(current.Ticks % TimeSpan.TicksPerSecond / 10);
                if (format.Parts.Any(part => part.Token is 'H' or 'G' or 'h' or 'g' or 'i' or 's' or 'u' or 'v' or 'a' or 'A')) hour = minute = second = micros = 0;
            }
            var specified = new HashSet<char>();
            string? meridian = null;
            for (var index = 0; index < format.Parts.Length; index++)
            {
                var token = format.Parts[index].Token;
                var input = captured[index];
                if (token == '+') continue;
                if (token == '!') { year = 1970; month = day = 1; hour = minute = second = micros = 0; specified.Clear(); continue; }
                if (token == '|')
                {
                    if (!specified.Contains('Y')) year = 1970;
                    if (!specified.Contains('m')) month = 1;
                    if (!specified.Contains('d')) day = 1;
                    if (!specified.Contains('H')) hour = 0;
                    if (!specified.Contains('i')) minute = 0;
                    if (!specified.Contains('s')) second = 0;
                    if (!specified.Contains('u')) micros = 0;
                    continue;
                }
                specified.Add(token switch { 'y' or 'X' or 'x' => 'Y', 'n' or 'M' or 'F' => 'm', 'j' => 'd', 'G' or 'h' or 'g' => 'H', 'v' => 'u', _ => token });
                if (token is '\0' or 'D' or 'l' or 'S') continue;
                if (token is 'e' or 'T' or 'O' or 'P' or 'p')
                {
                    if (basis.HasValue) { zone = (token, input); continue; }
                    if (token == 'p' && input == "Z") { zone = ('T', "UTC"); continue; }
                    if (token == 'e' && !TimezoneRule.ContainsIdentifier(input) &&
                        !(input.Length == 6 && input[3] == ':' && TimezoneRule.TryFixedOffset(input, out _))) return false;
                    if (token == 'T' && !TimezoneRule.ContainsAbbreviation(input) &&
                        !(input.Length == 8 && input.StartsWith("GMT", StringComparison.Ordinal) && TimezoneRule.TryFixedOffset(input, out _))) return false;
                    if (token is 'O' or 'P' or 'p' && !TimezoneRule.TryFixedOffset(input, out _)) return false;
                    zone = (token, input);
                    continue;
                }
                if (token == 'U')
                {
                    if (!long.TryParse(input, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var timestamp)) return false;
                    DateTime epochDate;
                    try { epochDate = DateTimeOffset.FromUnixTimeSeconds(timestamp).UtcDateTime; }
                    catch (ArgumentOutOfRangeException) { return false; }
                    year = epochDate.Year; month = epochDate.Month; day = epochDate.Day;
                    hour = epochDate.Hour; minute = epochDate.Minute; second = epochDate.Second;
                    if (!basis.HasValue) micros = 0;
                    zone = ('T', "UTC");
                    specified.UnionWith(['Y', 'm', 'd', 'H', 'i', 's', 'u']);
                    continue;
                }
                if (token is 'M' or 'F')
                {
                    month = Array.FindIndex(CalendarCulture.DateTimeFormat.MonthNames, name => name.Equals(input, StringComparison.OrdinalIgnoreCase)) + 1;
                    if (month == 0) month = Array.FindIndex(CalendarCulture.DateTimeFormat.AbbreviatedMonthNames, name => name.Equals(input, StringComparison.OrdinalIgnoreCase)) + 1;
                    if (month == 0) return false;
                    continue;
                }
                if (token is 'a' or 'A')
                {
                    if (basis.HasValue) { meridian = input; continue; }
                    if (input.Equals("am", StringComparison.OrdinalIgnoreCase)) { if (hour == 12) hour = 0; }
                    else if (hour != 12) hour += 12;
                    continue;
                }
                if (!int.TryParse(input, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)) return false;
                switch (token)
                {
                    case 'Y': case 'X': case 'x': year = number; break;
                    case 'y': year = number + (number < 70 ? 2000 : 1900); break;
                    case 'm': case 'n': month = number; break;
                    case 'd': case 'j': day = number; break;
                    case 'H': case 'G': hour = number; break;
                    case 'h': case 'g': if (number > 12) return false; hour = number; break;
                    case 'i': minute = number; break;
                    case 's': second = number; break;
                    case 'u': micros = int.Parse(input.PadRight(6, '0'), CultureInfo.InvariantCulture); break;
                    case 'v': micros = int.Parse(input.PadRight(3, '0'), CultureInfo.InvariantCulture) * 1000; break;
                    case 'z':
                        if (NormalizeDate(year, 1, number + 1, 0, 0, 0, 0) is not { } ordinal) return false;
                        year = ordinal.Year; month = ordinal.Month; day = ordinal.Day;
                        break;
                }
            }
            if (meridian is not null)
            {
                if (meridian.Equals("am", StringComparison.OrdinalIgnoreCase)) { if (hour == 12) hour = 0; }
                else if (hour != 12) hour += 12;
            }
            if (NormalizeDate(year, month, day, hour, minute, second, micros) is not { } result) return false;
            parsed = result;
            return true;
        }

        private static int? OffsetSeconds(DateTime date, (char Token, string Text)? zone)
        {
            if (zone is null) return 0;
            if (TimezoneRule.TryFixedOffset(zone.Value.Text, out var fixedOffset)) return fixedOffset;
            if (zone.Value.Token == 'T' && TimezoneRule.AbbreviationOffset(zone.Value.Text) is { } offset) return offset;
            try { return (int)TimeZoneInfo.FindSystemTimeZoneById(zone.Value.Text).GetUtcOffset(date).TotalSeconds; }
            catch (TimeZoneNotFoundException) { return null; }
            catch (InvalidTimeZoneException) { return null; }
        }

        private static string? RenderZone(char token, DateTime date, (char Token, string Text)? zone)
        {
            if (token is 'e' or 'T' && (zone is null || !TimezoneRule.TryFixedOffset(zone.Value.Text, out _)))
                return zone?.Text ?? "UTC";
            if (OffsetSeconds(date, zone) is not { } offset) return null;
            var compact = (offset < 0 ? "-" : "+") + (Math.Abs(offset) / 3600).ToString("D2", CultureInfo.InvariantCulture) +
                (Math.Abs(offset) / 60 % 60).ToString("D2", CultureInfo.InvariantCulture);
            var colon = compact.Insert(3, ":");
            return token switch
            {
                'O' => compact, 'P' => colon, 'p' => offset == 0 ? "Z" : colon,
                'e' => colon, _ => "GMT" + compact
            };
        }

        private static CultureInfo CreateCulture()
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.DateTimeFormat.Calendar = new GregorianCalendar { TwoDigitYearMax = 2069 };
            return CultureInfo.ReadOnly(culture);
        }

    }
}
