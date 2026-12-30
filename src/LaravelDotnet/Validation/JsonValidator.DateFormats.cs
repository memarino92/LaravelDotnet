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
        }

        private static Format Compile(string source)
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
                    pattern.Append("(?<p").Append(parts.Count).Append('>').Append(entry.Pattern).Append(')');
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
            return formats.Any(format => Matches(format, text));
        }

        private static bool Matches(Format format, string text)
        {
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
                    if (token == 'e' && !TimezoneRule.ContainsIdentifier(input)) return false;
                    if (token == 'T' && !TimezoneRule.ContainsAbbreviation(input)) return false;
                    if (token is 'O' or 'P')
                    {
                        var compact = input.Replace(":", "");
                        if (int.Parse(compact.AsSpan(3, 2), CultureInfo.InvariantCulture) > 59 || compact == "-0000") return false;
                    }
                }
                if (token == '\0' || token is 'e' or 'T' or 'O' or 'P' or 'D' or 'l')
                    pattern.Append('"').Append(input.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
                else pattern.Append(part.Text);
                parseText.Append(token == 'a' ? input.ToUpperInvariant() : input);
            }
            if (!DateTime.TryParseExact(parseText.ToString(), pattern.ToString(), CalendarCulture,
                DateTimeStyles.NoCurrentDateDefault, out var date)) return false;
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
    }
}
