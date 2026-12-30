using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed class DateFormatRule
    {
        private sealed record Part(char Token, string Text);
        private sealed record Format(string Source, Part[] Parts, Regex Pattern, bool HasYear);
        private readonly Format[] formats;
        private readonly Format firstComparison;
        public static CultureInfo ParsingCulture => CalendarCulture;
        public string[] Formats => formats.Select(format => format.Source).ToArray();
        private static readonly CultureInfo CalendarCulture = CreateCulture();
        private static readonly IReadOnlyDictionary<char, (string Pattern, string Format)> Tokens = new Dictionary<char, (string, string)>
        {
            ['Y'] = ("[0-9]{4}", "yyyy"), ['y'] = ("[0-9]{2}", "yy"),
            ['m'] = ("[0-9]{2}", "MM"), ['n'] = ("[0-9]{1,2}", "M"),
            ['d'] = ("[0-9]{2}", "dd"), ['j'] = ("[0-9]{1,2}", "d"),
            ['H'] = ("[0-9]{2}", "HH"), ['G'] = ("[0-9]{1,2}", "H"),
            ['h'] = ("[0-9]{2}", "hh"), ['g'] = ("[0-9]{1,2}", "h"),
            ['i'] = ("[0-9]{2}", "mm"), ['s'] = ("[0-9]{2}", "ss"),
            ['u'] = ("[0-9]{6}", "ffffff"), ['v'] = ("[0-9]{3}", "fff"),
            ['a'] = ("am|pm", "tt"), ['A'] = ("AM|PM", "tt"),
            ['M'] = ("[A-Za-z]+", "MMM"), ['F'] = ("[A-Za-z]+", "MMMM"),
            ['D'] = ("[A-Za-z]+", "ddd"), ['l'] = ("[A-Za-z]+", "dddd"),
            ['e'] = ("[A-Za-z0-9/_+:-]+", ""), ['T'] = ("[A-Za-z0-9+:-]+", ""),
            ['O'] = ("[+-][0-9]{4}", ""), ['P'] = ("[+-][0-9]{2}:[0-9]{2}", "")
        };

        public DateFormatRule(string? arguments)
        {
            var choices = arguments is null ? [] : ParseChoiceFields(arguments);
            if (choices.Length == 0 || choices.Any(choice => string.IsNullOrEmpty(choice)))
                throw new ArgumentException("Date format validation requires nonempty PHP formats.");
            formats = choices.Select(choice => Compile(choice!)).ToArray();
            firstComparison = Compile(choices[0]!, loose: true);
        }

        private static Format Compile(string source, bool loose = false)
        {
            var parts = new List<Part>();
            var pattern = new StringBuilder(@"\A");
            var hasYear = false;
            var zones = 0;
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
                else if (Tokens.TryGetValue(token, out var entry))
                {
                    if (token is 'e' or 'T' or 'O' or 'P' && ++zones > 1)
                        throw new ArgumentException("A date format may contain one timezone token.");
                    hasYear |= token is 'Y' or 'y';
                    var expression = loose && token is 'd' or 'm' or 'H' or 'h' or 'i' or 's' or 'y' ? "[0-9]{1,2}" :
                        loose && token == 'Y' ? "[0-9]{1,4}" : loose && token == 'u' ? "[0-9]{1,6}" :
                        loose && token == 'v' ? "[0-9]{1,3}" : entry.Pattern;
                    pattern.Append("(?<p").Append(parts.Count).Append('>').Append(expression).Append(')');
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
            pattern.Append(@"\z");
            return new(source, parts.ToArray(), new Regex(pattern.ToString(), RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
                TimeSpan.FromSeconds(1)), hasYear);
        }

        public bool Passes(JsonElement value)
        {
            if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) return false;
            var text = ScalarText(value);
            if (text.Contains('\0')) return false;
            return formats.Any(format => Matches(format, text, true, out _, out _));
        }

        public ParsedDate? ParseFirst(string text, ValidationRun run)
        {
            if (text.Contains('\0')) return null;
            if (!Matches(firstComparison, text, false, out var local, out var zone)) return null;
            if (zone is null) return LocalDate(local, run.TimeZone);
            if (TimezoneRule.TryFixedOffset(zone.Value.Text, out var fixedOffset)) return new(local.Ticks - (long)fixedOffset * TimeSpan.TicksPerSecond);
            if (zone.Value.Token == 'T' && TimezoneRule.AbbreviationOffset(zone.Value.Text) is { } abbreviationOffset)
                return new(local.Ticks - (long)abbreviationOffset * TimeSpan.TicksPerSecond);
            try { return LocalDate(local, TimeZoneInfo.FindSystemTimeZoneById(zone.Value.Text)); }
            catch (TimeZoneNotFoundException) { return null; }
            catch (InvalidTimeZoneException) { return null; }
        }

        private static bool Matches(Format format, string text, bool strict, out DateTime parsed, out (char Token, string Text)? zone)
        {
            parsed = default;
            zone = null;
            Match match;
            try { match = format.Pattern.Match(text); }
            catch (RegexMatchTimeoutException) { return false; }
            if (!match.Success) return false;
            var pattern = new StringBuilder();
            var parseText = new StringBuilder();
            var captured = new string[format.Parts.Length];
            if (!format.HasYear) { pattern.Append("yyyy'|'"); parseText.Append("1970|"); }
            for (var index = 0; index < format.Parts.Length; index++)
            {
                var part = format.Parts[index];
                var token = part.Token;
                var input = token == '\0' ? part.Text : match.Groups["p" + index.ToString(CultureInfo.InvariantCulture)].Value;
                captured[index] = input;
                if (token is 'e' or 'T' or 'O' or 'P')
                {
                    zone = (token, input);
                    if (token == 'e' && !TimezoneRule.ContainsIdentifier(input) &&
                        !(input.Length == 6 && input[3] == ':' && TimezoneRule.TryFixedOffset(input, out _))) return false;
                    if (token == 'T' && !TimezoneRule.ContainsAbbreviation(input) &&
                        !(input.Length == 8 && input.StartsWith("GMT", StringComparison.Ordinal) && TimezoneRule.TryFixedOffset(input, out _))) return false;
                    if (strict && (input is "-00:00" or "GMT-0000")) return false;
                    if (token is 'O' or 'P')
                    {
                        var compact = input.Replace(":", "");
                        if (int.Parse(compact.AsSpan(3, 2), CultureInfo.InvariantCulture) > 59 || strict && compact == "-0000") return false;
                    }
                }
                if (token == '\0' || token is 'e' or 'T' or 'O' or 'P' or 'D' or 'l')
                    pattern.Append('"').Append(input.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
                else pattern.Append(part.Text);
                var parseInput = token == 'a' ? input.ToUpperInvariant() : input;
                if (!strict)
                {
                    if (token is 'Y') parseInput = parseInput.PadLeft(4, '0');
                    else if (token is 'd' or 'm' or 'H' or 'h' or 'i' or 's' or 'y') parseInput = parseInput.PadLeft(2, '0');
                    else if (token is 'u' or 'v') parseInput = parseInput.PadRight(token == 'u' ? 6 : 3, '0');
                }
                parseText.Append(parseInput);
            }
            if (!DateTime.TryParseExact(parseText.ToString(), pattern.ToString(), CalendarCulture,
                DateTimeStyles.NoCurrentDateDefault, out var date))
            {
                if (strict || NormalizeParts(format, captured) is not { } normalized) return false;
                date = normalized;
            }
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
                if (part.Token == '\0' || part.Token is 'e' or 'T' or 'O' or 'P') rendered.Append(captured[index]);
                else
                {
                    var output = date.ToString(part.Text.Length == 1 ? "%" + part.Text : part.Text, CalendarCulture);
                    rendered.Append(part.Token == 'a' ? output.ToLowerInvariant() : output);
                }
            }
            return rendered.ToString() == text;
        }

        private static CultureInfo CreateCulture()
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.DateTimeFormat.Calendar = new GregorianCalendar { TwoDigitYearMax = 2069 };
            return CultureInfo.ReadOnly(culture);
        }

        private static DateTime? NormalizeParts(Format format, string[] captured)
        {
            string? Last(params char[] tokens)
            {
                for (var index = format.Parts.Length - 1; index >= 0; index--)
                    if (tokens.Contains(format.Parts[index].Token)) return captured[index];
                return null;
            }
            int Number(int fallback, params char[] tokens) => Last(tokens) is { } text ? int.Parse(text, CultureInfo.InvariantCulture) : fallback;
            var year = Number(1970, 'Y');
            if (Last('y') is { } shortYear) { year = int.Parse(shortYear, CultureInfo.InvariantCulture); year += year < 70 ? 2000 : 1900; }
            var month = Number(1, 'm', 'n');
            if (Last('F', 'M') is { } monthName)
            {
                month = Array.FindIndex(CalendarCulture.DateTimeFormat.MonthNames, name => name.Equals(monthName, StringComparison.OrdinalIgnoreCase)) + 1;
                if (month == 0) month = Array.FindIndex(CalendarCulture.DateTimeFormat.AbbreviatedMonthNames, name => name.Equals(monthName, StringComparison.OrdinalIgnoreCase)) + 1;
                if (month == 0) return null;
            }
            var hour = Number(0, 'H', 'G', 'h', 'g');
            if (Last('h', 'g') is not null && Last('a', 'A') is { } meridian)
                hour = hour % 12 + (meridian.Equals("pm", StringComparison.OrdinalIgnoreCase) ? 12 : 0);
            var microseconds = Last('u') is { } micros ? int.Parse(micros.PadRight(6, '0'), CultureInfo.InvariantCulture) :
                Last('v') is { } millis ? int.Parse(millis.PadRight(3, '0'), CultureInfo.InvariantCulture) * 1000 : 0;
            return NormalizeDate(year, month, Number(1, 'd', 'j'), hour, Number(0, 'i'), Number(0, 's'), microseconds);
        }
    }
}
