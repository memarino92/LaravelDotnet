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
            public string SourcePattern { get; } = pattern;
            public string Text { get; } = text ?? throw new ArgumentException("Validation messages and labels must not be null.");
            public string Pattern { get; } = EncodePattern(pattern);
            private readonly Regex? wildcard = pattern.Contains('*') ? new Regex("\\A" + Regex.Escape(EncodePattern(pattern))
                .Replace(@"\*", "[^.]*") + "\\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1)) : null;
            public bool Matches(string candidate) => Pattern == candidate || wildcard?.IsMatch(candidate) == true;
        }

        private readonly Entry[] templates;
        private readonly Entry[] attributes;
        private readonly Dictionary<string, Dictionary<string, string>> values;
        private readonly Dictionary<string, Func<JsonValidationMessageContext, string>> replacers;

        public ValidationMessages(IEnumerable<KeyValuePair<string, string>> templates, IEnumerable<KeyValuePair<string, string>> attributes,
            IEnumerable<KeyValuePair<string, IReadOnlyDictionary<string, string>>> values,
            IEnumerable<KeyValuePair<string, Func<JsonValidationMessageContext, string>>> replacers)
        {
            this.templates = templates.Select(pair => new Entry(pair.Key, pair.Value)).ToArray();
            this.attributes = attributes.Select(pair => new Entry(pair.Key, pair.Value)).ToArray();
            this.values = values.ToDictionary(pair => Identity(ParsePath(pair.Key).Select(segment => segment.Name)),
                pair => pair.Value.ToDictionary(alias => alias.Key, alias => alias.Value ?? throw new ArgumentException("Value aliases must not be null."), StringComparer.Ordinal), StringComparer.Ordinal);
            this.replacers = replacers.ToDictionary(pair => NormalizeRuleName(pair.Key),
                pair => pair.Value ?? throw new ArgumentException("Message replacers must not be null."), StringComparer.Ordinal);
        }

        private ValidationMessages(ValidationMessages inherited, ValidationMessages local)
        {
            templates = [.. local.templates, .. inherited.templates];
            attributes = [.. local.attributes, .. inherited.attributes];
            values = new(inherited.values, StringComparer.Ordinal);
            foreach (var pair in local.values) values[pair.Key] = pair.Value;
            replacers = new(inherited.replacers, StringComparer.Ordinal);
            foreach (var pair in local.replacers) replacers[pair.Key] = pair.Value;
        }
        public ValidationMessages WithOverrides(ValidationMessages local) => new(this, local);
        public ValidationMessages WithNativeLiteralLabel(string[] path)
        {
            if (!path.Any(part => part.Contains('.') || part.Contains('*'))) return this;
            var original = string.Join('.', path);
            var label = attributes.FirstOrDefault(entry => entry.SourcePattern == original)?.Text ?? original;
            var escaped = string.Join('.', path.Select(part => part.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(".", @"\.", StringComparison.Ordinal).Replace("*", @"\*", StringComparison.Ordinal)));
            return WithOverrides(new ValidationMessages([], new Dictionary<string, string> { [escaped] = label }, [], []));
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
            return Positions(Label(Identity(path), string.Join('.', path)), path);
        }
        private string ReferenceDisplay(string[] path, ValidationRun run)
        {
            var name = string.Join('.', path);
            // PHP restores literal dots in parameters before looking up reference labels.
            // Reference labels are inserted after positional placeholders have already been expanded.
            var fallback = run.WildcardAttributes.Contains(JsonSerializer.Serialize(path)) ? name : ReferenceFallback(name);
            return Label(EncodePattern(name), fallback, normalize: false);
        }
        private static string ReferenceFallback(string name)
        {
            var result = new StringBuilder();
            var start = true;
            foreach (var rune in name.EnumerateRunes())
            {
                if (rune.Value is ' ' or '\t' or '\n' or '\r' or '\f' or '\v') { start = true; continue; }
                if (Rune.IsWhiteSpace(rune)) continue;
                var value = start && rune.Value is >= 'a' and <= 'z' ? Rune.ToUpperInvariant(rune) : rune;
                start = false;
                if (result.Length > 0 && value.Value is >= 'A' and <= 'Z') result.Append('_');
                result.Append(value.ToString());
            }
            return result.ToString().ToLowerInvariant().Replace('_', ' ');
        }
        private string Label(string identity, string fallback, bool normalize = true)
        {
            var selected = attributes.FirstOrDefault(entry => entry.Pattern == identity) ?? attributes.FirstOrDefault(entry => entry.Matches(identity));
            var label = selected?.Text;
            return string.IsNullOrEmpty(label) || label == "0" ? normalize ? fallback.Replace('_', ' ') : fallback : label;
        }

        public string Value(string[] path, object? value)
        {
            if (value is JsonElement json) value = JsonData.ConvertJson(json);
            if (Arr.Accessible(value)) return "array";
            var key = value switch
            {
                null => "", bool flag => flag ? "1" : "0",
                double or float or decimal => DataNumber.Integer(value, 0, strict: false)?.ToString(CultureInfo.InvariantCulture) ?? "0",
                _ => Str.StringValue(value)
            };
            return values.TryGetValue(Identity(path), out var aliases) && aliases.TryGetValue(key, out var alias) ? alias : DisplayConditionValue(value);
        }

        private static IEnumerable<string> ClassCandidates(string name, string messageClass, bool file, string[] path)
        {
            var classPath = messageClass.Split('.');
            yield return Identity([.. path, .. classPath]);
            yield return Identity(classPath);
            yield return Identity(path);
            if (!file) yield return Identity([.. path, .. name.Split('.')]);
        }
        public string? ClassTemplate(string name, string messageClass, Field field, string[] path, ValidationRun run) =>
            ClassCandidates(name, messageClass, !run.IsNumeric(field) && !field.Array && field.File, path)
                .Select(candidate => templates.FirstOrDefault(entry => entry.Matches(candidate))?.Text).FirstOrDefault(template => template is not null);

        public string Format(Check check, Field field, string[] path, JsonElement value, ValidationRun run, string fallback, bool expandFallback = false, string? messageClass = null, string? classAlias = null)
        {
            var name = check.Custom?.MessageName ?? check.Name;
            replacers.TryGetValue(NormalizeRuleName(name), out var replacer);
            var type = run.IsNumeric(field) ? "numeric" : field.Array ? "array" : field.File ? "file" : "string";
            var size = check.Kind is Rule.Gt or Rule.Gte or Rule.Lt or Rule.Lte ||
                check.Kind == Rule.SizeCheck && check.Size!.Name is "size" or "min" or "max" or "between";
            var candidates = new List<string>();
            var rulePath = name.Split('.');
            if (messageClass is not null)
            {
                candidates.AddRange(ClassCandidates(classAlias ?? name, messageClass, type == "file", path));
            }
            else
            {
                if (size) candidates.Add(Identity([.. path, .. rulePath, type]));
                candidates.Add(Identity([.. path, .. rulePath]));
                if (size) candidates.Add(Identity([.. rulePath, type]));
                candidates.Add(Identity(rulePath));
                candidates.Add(Identity(path));
            }
            string? template = null;
            foreach (var candidate in candidates)
            {
                template = templates.FirstOrDefault(entry => entry.Matches(candidate))?.Text;
                if (template is not null) break;
            }
            var label = Display(path);
            if (!expandFallback && template is null && check.Custom is null && replacer is null && (HasPresenceReferences(check.Kind) || check.Condition is not null || check.Reference is not null || check.Kind is Rule.Same or Rule.Different or Rule.DateEquals or Rule.BeforeDate or Rule.BeforeOrEqualDate or Rule.AfterDate or Rule.AfterOrEqualDate))
            {
                fallback = DefaultTemplate(check, field, run) ?? fallback;
                expandFallback = true;
            }
            if (!expandFallback && template is null && check.Custom is null && replacer is null)
            {
                // The default suffix already contains values; don't reinterpret placeholders inside input data.
                var at = fallback.IndexOf(":attribute", StringComparison.Ordinal);
                return at < 0 ? fallback : fallback[..at] + label + fallback[(at + 10)..];
            }
            var message = Variants(template ?? (check.Custom is null && replacer is not null ? DefaultTemplate(check, field, run) ?? fallback : fallback), "attribute", label);
            if (!field.File && value.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
                message = message.Replace(":input", Value(path, JsonData.ConvertJson(value)), StringComparison.Ordinal);
            message = Positions(message, path);
            if (replacer is not null)
            {
                var attributeName = string.Join('.', path);
                var context = new JsonValidationMessageContext(message, name, attributeName, run.Root, value,
                    MessageParameters(check, field, path),
                    attribute => Display(attribute == attributeName ? path : ParsePath(attribute).Select(segment => segment.Name).ToArray()),
                    (attribute, candidate) => Value(attribute == attributeName ? path : ParsePath(attribute).Select(segment => segment.Name).ToArray(), candidate));
                return replacer(context) ?? throw new InvalidOperationException("A validation message replacer returned null.");
            }
            var parameters = check.MessageParameters ?? [];
            string Parameter(int index) => index < parameters.Length ? parameters[index] ?? "" : "";
            switch (check.Kind)
            {
                case Rule.DateFormat: message = message.Replace(":format", check.DateFormat?.Formats[0] ?? Parameter(0), StringComparison.Ordinal); break;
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
                case Rule.MultipleOf: message = message.Replace(":value", Parameter(0), StringComparison.Ordinal); break;
                case Rule.Encoding: message = message.Replace(":encoding", Parameter(0)); break;
                case Rule.Dimensions:
                    foreach (var pair in ImageDimensionsConstraint.Named(parameters)) message = message.Replace(":" + pair.Key, pair.Value ?? "", StringComparison.Ordinal);
                    break;
                case Rule.Extensions or Rule.Mimes or Rule.Mimetypes or Rule.Affix or Rule.Membership or Rule.DoesntContain or Rule.ArrayKeys or Rule.RequiredArrayKeys or Rule.InArrayKeys:
                    var choices = parameters.Select(parameter => Value(path, parameter)).ToArray();
                    message = Variants(message, "values", string.Join(", ", choices), string.Join(", ", choices.Select(UpperFirst)));
                    if (check.Kind == Rule.ArrayKeys)
                    {
                        var messagePath = string.Join('.', path).Split('.');
                        var current = run.NativeRoot is null ? JsonData.ConvertJson(ReadPath(run.Root, messagePath)) : FilePolicy.NativePlain(ReadNativeValue(run.NativeRoot, messagePath));
                        var unexpected = Arr.Accessible(current) ? Arr.Entries(current!).Where(entry => !VisibleArrayKey(entry.Key) || !parameters.Contains(entry.Key, StringComparer.Ordinal))
                            .Select(entry => Value(path, VisibleArrayKey(entry.Key) ? entry.Key : ProtectNativeLiteralKey(entry.Key))).ToArray() : [];
                        message = Variants(message, "unexpected", string.Join(", ", unexpected));
                    }
                    break;
            }
            if (check.Condition is { } condition)
            {
                var keys = ResolveOtherPath(condition.Other, field, path);
                if (check.Kind is Rule.PresentUnless or Rule.MissingUnless)
                    message = message.Replace(":other", ReferenceDisplay(keys, run), StringComparison.Ordinal).Replace(":value", Value(keys, condition.Values[0]), StringComparison.Ordinal);
                else if (check.Kind is Rule.RequiredUnless or Rule.ProhibitedUnless)
                {
                    message = Variants(message, "other", ReferenceDisplay(keys, run));
                    var choices = condition.Values.Select(candidate => Value(keys, candidate)).ToArray();
                    message = Variants(message, "values", string.Join(", ", choices), string.Join(", ", choices.Select(UpperFirst)));
                }
                else
                {
                    message = Variants(message, "other", ReferenceDisplay(keys, run));
                    // Laravel restores escaped dots before the message replacer reads the data.
                    // That late lookup treats them as nested paths, including for value aliases.
                    var messageKeys = string.Join('.', keys).Split('.');
                    message = Variants(message, "value", Value(messageKeys, JsonData.ConvertJson(ReadPath(run.Root, messageKeys))));
                }
            }
            else if (check.Others is { } presenceReferences && HasPresenceReferences(check.Kind))
            {
                var labels = presenceReferences.Select(reference => ReferenceDisplay(ResolveOtherPath(reference, field, path), run)).ToArray();
                message = Variants(message, check.Kind == Rule.Prohibits ? "other" : "values", string.Join(" / ", labels), string.Join(" / ", labels.Select(UpperFirst)));
            }
            else if (check.Others is { Length: > 0 } consentReferences && check.Kind is (Rule.RequiredIfAccepted or Rule.RequiredIfDeclined or Rule.ProhibitedIfAccepted or Rule.ProhibitedIfDeclined))
                message = Variants(message, "other", ReferenceDisplay(ResolveOtherPath(consentReferences[0], field, path), run));
            else if (check.Others is { Length: > 0 } equalityReferences && check.Kind is Rule.Same or Rule.Different)
                message = Variants(message, "other", ReferenceDisplay(ResolveOtherPath(equalityReferences[0], field, path), run));
            else if (check.Others is { Length: > 0 } dateReferences && check.Kind is Rule.DateEquals or Rule.BeforeDate or Rule.BeforeOrEqualDate or Rule.AfterDate or Rule.AfterOrEqualDate)
            {
                var keys = ResolveOtherPath(dateReferences[0], field, path);
                var parameter = string.Join('.', keys);
                var parsed = check.Kind == Rule.DateEquals && check.MessageParameters is { Length: > 0 } arguments && arguments[0] is null ? null : ParseDateText(parameter, run);
                var display = parsed is { UnixSeconds: not 0 } ? Value(path, parameter) : ReferenceDisplay(keys, run);
                message = message.Replace(":date", display, StringComparison.Ordinal);
            }
            else if (check.Others is { Length: > 0 } references)
            {
                var paths = references.Select(reference => ResolveOtherPath(reference, field, path)).ToArray();
                var labels = paths.Select(Display).ToArray();
                if (check.Kind is not (Rule.Gt or Rule.Gte or Rule.Lt or Rule.Lte))
                {
                    message = Variants(message, "other", labels[0]);
                    message = Variants(message, "values", string.Join(", ", labels), string.Join(", ", labels.Select(UpperFirst)));
                }
                if (check.Kind is Rule.Gt or Rule.Gte or Rule.Lt or Rule.Lte)
                {
                    var messagePath = string.Join('.', paths[0]).Split('.');
                    var other = ReadPath(run.Root, messagePath);
                    var measured = other.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? ReferenceDisplay(messagePath, run) :
                        run.IsNumeric(field) && IsNumeric(other, strict: false) ? TextOrNumber(other)! :
                        (other.ValueKind is JsonValueKind.Array or JsonValueKind.Object ? Entries(other).Count() :
                            ScalarText(other).EnumerateRunes().Count()).ToString(CultureInfo.InvariantCulture);
                    if (run.NativeRoot is not null && TryReadNativeValue(run.NativeRoot, messagePath, out var nativeOther) && nativeOther is not null)
                        measured = NativeMeasureText(FilePolicy.NativePlain(nativeOther), run.IsNumeric(field));
                    message = message.Replace(":value", measured, StringComparison.Ordinal);
                }
            }
            else if (check.Reference is { } reference)
                message = Variants(message, "other", ReferenceDisplay(reference.Path.Select(segment => segment.Name).ToArray(), run));
            return message;
        }

        private static string?[] MessageParameters(Check check, Field field, string[] path)
        {
            if (check.Kind == Rule.DateEquals && check.MessageParameters is { } dateParameters) return (string?[])dateParameters.Clone();
            if (check.Database is { } database) return (string?[])database.Parameters.Clone();
            static string Reference(string[] keys) => string.Join('.', keys.Select(key => key.Replace(".", @"\.").Replace("*", @"\*")));
            if (check.Custom is not null) return (string?[])check.Parameters!.Clone();
            if (check.Condition is { } condition)
                return [Reference(ResolveOtherPath(condition.Other, field, path)), .. condition.Values];
            if (check.Others is { } others) return others.Select(reference => (string?)Reference(ResolveOtherPath(reference, field, path))).ToArray();
            return (string?[])(check.MessageParameters ?? []).Clone();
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
