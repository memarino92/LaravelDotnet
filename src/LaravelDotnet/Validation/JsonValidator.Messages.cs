using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed class ValidationMessages
    {
        private sealed class Entry(string pattern, string text)
        {
            public string Text { get; } = text ?? throw new ArgumentException("Validation messages and labels must not be null.");
            public string Pattern { get; } = EncodePattern(pattern);
            private readonly Regex? wildcard = pattern.Contains('*') ? new Regex("\\A" + Regex.Escape(EncodePattern(pattern))
                .Replace(@"\*", "[^.]*") + "\\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1)) : null;
            public bool Matches(string candidate) => Pattern == candidate || wildcard?.IsMatch(candidate) == true;
        }

        private readonly Entry[] templates;
        private readonly Entry[] attributes;

        public ValidationMessages(IEnumerable<KeyValuePair<string, string>> templates, IEnumerable<KeyValuePair<string, string>> attributes)
        {
            this.templates = templates.Select(pair => new Entry(pair.Key, pair.Value)).ToArray();
            this.attributes = attributes.Select(pair => new Entry(pair.Key, pair.Value)).ToArray();
        }

        private static string EncodeKey(string text) => text.Replace("%", "%25").Replace(".", "%2E").Replace("*", "%2A").Replace("\\", "%5C");
        private static string Identity(IEnumerable<string> path) => string.Join('.', path.Select(EncodeKey));

        private static string EncodePattern(string text)
        {
            var result = new StringBuilder();
            for (var index = 0; index < text.Length; index++)
            {
                var character = text[index];
                if (character == '\\' && index + 1 < text.Length && text[index + 1] is '.' or '*' or '\\')
                    result.Append(EncodeKey(text[++index].ToString()));
                else if (character is '.' or '*') result.Append(character);
                else result.Append(EncodeKey(character.ToString()));
            }
            return result.ToString();
        }

        public string Display(string[] path)
        {
            var identity = Identity(path);
            var selected = attributes.FirstOrDefault(entry => entry.Pattern == identity) ?? attributes.FirstOrDefault(entry => entry.Matches(identity));
            var label = selected?.Text;
            return Positions(string.IsNullOrEmpty(label) || label == "0" ? string.Join('.', path).Replace('_', ' ') : label, path);
        }

        public string Format(Check check, Field field, string[] path, JsonElement value, ValidationRun run, string fallback)
        {
            var name = check.Custom?.MessageName ?? check.Name;
            var type = run.IsNumeric(field) ? "numeric" : value.ValueKind is JsonValueKind.Array or JsonValueKind.Object ? "array" : "string";
            var size = check.Kind is Rule.Gt or Rule.Gte or Rule.Lt or Rule.Lte ||
                check.Kind == Rule.SizeCheck && check.Size!.Name is "size" or "min" or "max" or "between";
            var candidates = new List<string>();
            if (size) candidates.Add(Identity([.. path, name, type]));
            candidates.Add(Identity([.. path, name]));
            if (size) candidates.Add(Identity([name, type]));
            candidates.Add(Identity([name]));
            candidates.Add(Identity(path));
            string? template = null;
            foreach (var candidate in candidates)
            {
                template = templates.FirstOrDefault(entry => entry.Matches(candidate))?.Text;
                if (template is not null) break;
            }
            var label = Display(path);
            if (template is null && check.Custom is null)
            {
                // The default suffix already contains values; don't reinterpret placeholders inside input data.
                var at = fallback.IndexOf(":attribute", StringComparison.Ordinal);
                return at < 0 ? fallback : fallback[..at] + label + fallback[(at + 10)..];
            }
            var message = Variants(template ?? fallback, "attribute", label);
            if (value.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
                message = message.Replace(":input", DisplayConditionValue(JsonData.ConvertJson(value)), StringComparison.Ordinal);
            message = Positions(message, path);
            var parameters = check.MessageParameters ?? [];
            string Parameter(int index) => index < parameters.Length ? parameters[index] ?? "" : "";
            switch (check.Kind)
            {
                case Rule.SizeCheck:
                    var limit = check.Size!;
                    message = limit.Name switch
                    {
                        "min" or "min_digits" => message.Replace(":min", limit.LowerText),
                        "max" or "max_digits" => message.Replace(":max", limit.UpperText),
                        "between" or "digits_between" => message.Replace(":min", limit.LowerText).Replace(":max", limit.UpperText),
                        "digits" => message.Replace(":digits", limit.LowerText),
                        _ => message.Replace(":size", limit.LowerText)
                    };
                    break;
                case Rule.Decimal: message = message.Replace(":decimal", check.Places!.Display); break;
                case Rule.MultipleOf: message = Variants(message, "value", Parameter(0)); break;
                case Rule.Affix or Rule.Membership or Rule.DoesntContain or Rule.ArrayKeys or Rule.RequiredArrayKeys or Rule.InArrayKeys:
                    var choices = parameters.Select(parameter => DisplayConditionValue(parameter)).ToArray();
                    message = Variants(message, "values", string.Join(", ", choices), string.Join(", ", choices.Select(UpperFirst)));
                    break;
            }
            if (check.Condition is { } condition)
            {
                var keys = ResolveOtherPath(condition.Other, field, path);
                message = Variants(message, "other", Display(keys));
                if (check.Kind is Rule.RequiredUnless or Rule.ProhibitedUnless)
                {
                    var choices = condition.Values.Select(DisplayConditionValue).ToArray();
                    message = Variants(message, "values", string.Join(", ", choices), string.Join(", ", choices.Select(UpperFirst)));
                }
                else
                    message = Variants(message, "value", check.Kind is Rule.PresentUnless or Rule.MissingUnless
                        ? DisplayConditionValue(condition.Values[0]) : DisplayConditionValue(JsonData.ConvertJson(ReadPath(run.Root, keys))));
            }
            else if (check.Others is { Length: > 0 } references)
            {
                var paths = references.Select(reference => ResolveOtherPath(reference, field, path)).ToArray();
                var labels = paths.Select(Display).ToArray();
                message = Variants(message, "other", labels[0]);
                message = Variants(message, "values", string.Join(", ", labels), string.Join(", ", labels.Select(UpperFirst)));
                if (check.Kind is Rule.Gt or Rule.Gte or Rule.Lt or Rule.Lte)
                {
                    var other = ReadPath(run.Root, paths[0]);
                    var measured = other.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? labels[0] :
                        run.IsNumeric(field) && IsNumeric(other, strict: false) ? TextOrNumber(other)! :
                        (other.ValueKind is JsonValueKind.Array or JsonValueKind.Object ? Entries(other).Count() :
                            ScalarText(other).EnumerateRunes().Count()).ToString(CultureInfo.InvariantCulture);
                    message = message.Replace(":value", measured, StringComparison.Ordinal);
                }
            }
            else if (check.Reference is { } reference)
                message = Variants(message, "other", Display(reference.Path.Select(segment => segment.Name).ToArray()));
            return message;
        }

        private static string Variants(string message, string name, string value, string? capitalized = null) => message
            .Replace(":" + name.ToUpperInvariant(), value.ToUpperInvariant(), StringComparison.Ordinal)
            .Replace(":" + UpperFirst(name), capitalized ?? UpperFirst(value), StringComparison.Ordinal)
            .Replace(":" + name, value, StringComparison.Ordinal);

        private static string UpperFirst(string value) => value.Length > 0 && Rune.TryGetRuneAt(value, 0, out var first)
            ? Rune.ToUpperInvariant(first) + value[first.Utf16SequenceLength..] : value;

        private static string Positions(string message, string[] path)
        {
            string[] words = ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth"];
            var index = 0;
            foreach (var segment in path)
            {
                if (!NumericString().IsMatch(segment)) continue;
                var number = (decimal)(DataNumber.Integer(segment, 0, strict: false) ?? 0);
                var word = index < words.Length ? words[index] : "other";
                foreach (var kind in new[] { "ordinal-position", "position", "index" })
                {
                    var position = kind == "index" ? number : number + 1;
                    var text = position.ToString(CultureInfo.InvariantCulture);
                    if (kind == "ordinal-position")
                    {
                        var absolute = Math.Abs(position);
                        text += absolute % 100 is >= 11 and <= 13 ? "th" : (absolute % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
                    }
                    if (index == 0) message = message.Replace(":" + kind, text, StringComparison.OrdinalIgnoreCase);
                    message = message.Replace(":" + word + "-" + kind, text, StringComparison.OrdinalIgnoreCase);
                }
                index++;
            }
            return message;
        }
    }
}
