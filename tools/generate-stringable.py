#!/usr/bin/env python3
"""Generate typed Stringable forwarding methods and the PHP observation inventory."""
import argparse
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CONDITIONALS = [
    ("Contains", "object? needles", "Contains(needles)"),
    ("ContainsAll", "object needles", "ContainsAll(needles)"),
    ("Empty", "", "IsEmpty()"),
    ("NotEmpty", "", "IsNotEmpty()"),
    ("EndsWith", "object? needles", "EndsWith(needles)"),
    ("DoesntEndWith", "object? needles", "DoesntEndWith(needles)"),
    ("Exactly", "object? other", "Exactly(other)"),
    ("NotExactly", "object? other", "!Exactly(other)"),
    ("Is", "object? pattern", "Is(pattern)"),
    ("IsAscii", "", "IsAscii()"),
    ("IsUuid", "", "IsUuid()"),
    ("IsUlid", "", "IsUlid()"),
    ("StartsWith", "object? needles", "StartsWith(needles)"),
    ("DoesntStartWith", "object? needles", "DoesntStartWith(needles)"),
    ("Test", "object? pattern", "Test(pattern)"),
]
METHODS = [
    ("UriValue ToUri()", "new(value.AsSpan())"),
    ("Stringable Hash(string algorithm)", "New(StringHashing.Digest(value, algorithm))"),
    ("Stringable Markdown(object? options = null, IEnumerable<Markdig.IMarkdownExtension>? extensions = null)", "New(Str.MarkdownUtf8(value, options, extensions))"),
    ("Stringable InlineMarkdown(object? options = null, IEnumerable<Markdig.IMarkdownExtension>? extensions = null)", "New(Str.InlineMarkdownUtf8(value, options, extensions))"),
    ('Stringable Slug(string separator = "-", string? language = "en", object? dictionary = null)', "New(Str.SlugUtf8(value, separator, language, dictionary))"),
    ('Stringable Transliterate(string? unknown = "?", bool strict = false)', "New(Str.TransliterateUtf8(value, unknown is null ? null : Utf8.GetBytes(unknown), strict))"),
    ('Stringable Ascii(string language = "en")', "New(Str.AsciiUtf8(value, language))"),
    ("Stringable Lower()", "New(Str.ConvertCase(value, StringCaseMode.Lower))"),
    ("Stringable Upper()", "New(Str.ConvertCase(value, StringCaseMode.Upper))"),
    ("Stringable Title()", "New(Str.ConvertCase(value, StringCaseMode.Title))"),
    ("Stringable ConvertCase(StringCaseMode mode = StringCaseMode.Fold, Encoding? encoding = null)", "New(Str.ConvertCase(value, mode, encoding))"),
    ("Stringable Trim(string? characters = null)", "New(characters is null ? Str.TrimUtf8(value) : Str.TrimUtf8(value, Utf8.GetBytes(characters)))"),
    ("Stringable Ltrim(string? characters = null)", "New(characters is null ? Str.LtrimUtf8(value) : Str.LtrimUtf8(value, Utf8.GetBytes(characters)))"),
    ("Stringable Rtrim(string? characters = null)", "New(characters is null ? Str.RtrimUtf8(value) : Str.RtrimUtf8(value, Utf8.GetBytes(characters)))"),
    ("Stringable ToBase64()", "New(Str.ToBase64(value))"),
    ("Stringable FromBase64(bool strict = false)", "New(Str.FromBase64(value, strict) ?? [])"),
    ("Stringable Apa()", "New(Str.Apa(Text))"),
    ("Stringable Headline()", "New(Str.Headline(Text))"),
    ("Stringable Lcfirst()", "New(Str.Lcfirst(Text))"),
    ("Stringable Ucfirst()", "New(Str.Ucfirst(Text))"),
    ("Stringable Ucwords(string separators = \" \\t\\r\\n\\f\\v\")", "New(Str.Ucwords(Text, separators))"),
    ("Stringable Camel()", "New(Str.Camel(Text))"),
    ("Stringable Kebab()", "New(Str.Kebab(Text))"),
    ("Stringable Snake(string delimiter = \"_\")", "New(Str.Snake(Text, delimiter))"),
    ("Stringable Studly(bool normalize = false)", "New(Str.Studly(Text, normalize))"),
    ("Stringable Pascal(bool normalize = false)", "New(Str.Pascal(Text, normalize))"),
    ("Stringable Initials(bool capitalize = false)", "New(Str.Initials(Text, capitalize))"),
    ("Stringable Counted(long count)", "New(Str.Counted(Text, count))"),
    ("Stringable Counted<T>(IEnumerable<T> count)", "New(Str.Counted(Text, count))"),
    ("Stringable Plural(long count = 2, bool prependCount = false)", "New(Str.Plural(Text, count, prependCount))"),
    ("Stringable Plural<T>(IReadOnlyCollection<T> count, bool prependCount = false)", "New(Str.Plural(Text, count, prependCount))"),
    ("Stringable PluralPascal(long count = 2)", "New(Str.PluralPascal(Text, count))"),
    ("Stringable PluralStudly(long count = 2)", "New(Str.PluralStudly(Text, count))"),
    ("Stringable Singular()", "New(Str.Singular(Text))"),
    ("Stringable Take(int limit)", "New(Str.Take(Text, limit))"),
    ("Stringable Substr(int start, int? length = null)", "New(Str.Substr(Text, start, length))"),
    ("string? CharAt(object? index)", "DataNumber.Integer(index, null, strict: true) is { } number && number is >= int.MinValue and <= int.MaxValue ? Str.CharAt(Text, (int)number) : null"),
    ("Stringable Reverse()", "New(Str.Reverse(Text))"),
    ("Stringable Repeat(int times)", "New(Str.Repeat(Text, times))"),
    ("int Length(Encoding? encoding = null)", "Str.Length(Decode(encoding))"),
    ("int WordCount(string? characters = null)", "Str.WordCount(value, characters is null ? [] : Utf8.GetBytes(characters))"),
    ("Stringable WordWrap(int characters = 75, string lineBreak = \"\\n\", bool cutLongWords = false)", "New(Str.WordWrap(Text, characters, lineBreak, cutLongWords))"),
    ("Stringable Words(int words = 100, string end = \"...\")", "New(Str.Words(Text, words, end))"),
    ("Stringable Limit(int limit = 100, string? end = \"...\", bool preserveWords = false)", "New(Str.Limit(Text, limit, end, preserveWords))"),
    ("string? Excerpt(string? phrase = \"\", int radius = 100, string? omission = \"...\")", "Str.Excerpt(Text, phrase, radius, omission)"),
    ("Stringable Deduplicate(string characters = \" \")", "New(Str.Deduplicate(Text, characters))"),
    ("Stringable Deduplicate(IEnumerable<string> characters)", "New(Str.Deduplicate(Text, characters))"),
    ("Stringable After(string search)", "New(Str.After(Text, search))"),
    ("Stringable After(long search)", "New(Str.After(Text, search))"),
    ("Stringable AfterLast(string search)", "New(Str.AfterLast(Text, search))"),
    ("Stringable AfterLast(long search)", "New(Str.AfterLast(Text, search))"),
    ("Stringable Before(string search)", "New(Str.Before(Text, search))"),
    ("Stringable Before(long search)", "New(Str.Before(Text, search))"),
    ("Stringable BeforeLast(string search)", "New(Str.BeforeLast(Text, search))"),
    ("Stringable BeforeLast(long search)", "New(Str.BeforeLast(Text, search))"),
    ("Stringable Between(object from, object to)", "New(Str.Between(Text, from, to))"),
    ("Stringable BetweenFirst(object from, object to)", "New(Str.BetweenFirst(Text, from, to))"),
    ("Stringable Start(string prefix)", "New(Str.Start(Text, prefix))"),
    ("Stringable Finish(string suffix)", "New(Str.Finish(Text, suffix))"),
    ("Stringable Wrap(string before, string? after = null)", "New(Str.Wrap(Text, before, after))"),
    ("Stringable Unwrap(string before, string? after = null)", "New(Str.Unwrap(Text, before, after))"),
    ("bool Contains(object? needles, bool ignoreCase = false)", "Str.Contains(Text, needles, ignoreCase)"),
    ("bool ContainsAll(object needles, bool ignoreCase = false)", "Str.ContainsAll(Text, needles, ignoreCase)"),
    ("bool DoesntContain(object? needles, bool ignoreCase = false)", "Str.DoesntContain(Text, needles, ignoreCase)"),
    ("bool StartsWith(object? needles)", "Str.StartsWith(Text, needles)"),
    ("bool DoesntStartWith(object? needles)", "Str.DoesntStartWith(Text, needles)"),
    ("bool EndsWith(object? needles)", "Str.EndsWith(Text, needles)"),
    ("bool DoesntEndWith(object? needles)", "Str.DoesntEndWith(Text, needles)"),
    ("bool IsAscii()", "Str.IsAscii(Encoding.Latin1.GetString(value))"),
    ("bool IsJson()", "Str.IsJson(Text)"),
    ("bool Is(object? patterns, bool ignoreCase = false)", "patterns is IEnumerable sequence && patterns is not string ? Str.IsAny(Arr.IterableEntries(sequence).Select(entry => Str.StringValue(entry.Value)), Text, ignoreCase) : Str.Is(patterns is null ? null : Str.StringValue(patterns), Text, ignoreCase)"),
    ("bool IsUuid(object? version = null)", "Str.IsUuid(Text, version)"),
    ("bool IsUlid()", "Str.IsUlid(Text)"),
    ("bool IsUrl(params string[] protocols)", "Str.IsUrl(Text, protocols)"),
    ("Stringable Squish()", "New(Str.Squish(Text))"),
    ("Stringable ChopStart(params string[] needles)", "New(Str.ChopStart(Text, needles))"),
    ("Stringable ChopEnd(params string[] needles)", "New(Str.ChopEnd(Text, needles))"),
    ("Stringable Replace(object? search, object? replacement, bool caseSensitive = true)", "New(Str.Replace(search, replacement, Text, caseSensitive))"),
    ("Stringable Remove(object? search, bool caseSensitive = true)", "New(Str.Remove(search, Text, caseSensitive))"),
    ("Stringable ReplaceArray(string search, IEnumerable replacements)", "New(Str.ReplaceArray(search, replacements, Text))"),
    ("Stringable ReplaceFirst(object search, string replacement)", "New(Str.ReplaceFirst(search, replacement, Text))"),
    ("Stringable ReplaceLast(object search, string replacement)", "New(Str.ReplaceLast(search, replacement, Text))"),
    ("Stringable ReplaceStart(object search, string replacement)", "New(Str.ReplaceStart(search, replacement, Text))"),
    ("Stringable ReplaceEnd(object search, string replacement)", "New(Str.ReplaceEnd(search, replacement, Text))"),
    ("Stringable Swap(IReadOnlyDictionary<string, string> map)", "New(Str.Swap(map, Text))"),
    ("Stringable SubstrReplace(object? replacement, int offset = 0, int? length = null)", "New(Str.SubstrReplace(Text, replacement, offset, length))"),
    ("Stringable PadLeft(int length, string pad = \" \")", "New(Str.PadLeft(Text, length, pad))"),
    ("Stringable PadRight(int length, string pad = \" \")", "New(Str.PadRight(Text, length, pad))"),
    ("Stringable PadBoth(int length, string pad = \" \")", "New(Str.PadBoth(Text, length, pad))"),
    ("int? Position(string needle, int offset = 0, Encoding? encoding = null)", "Str.Position(Decode(encoding), needle, offset)"),
    ("int SubstrCount(string needle, int offset = 0, int? length = null)", "Str.SubstrCount(Text, needle, offset, length)"),
    ("Stringable Mask(string character, int index, int? length = null, Encoding? encoding = null)", "NewEncoded(Str.Mask(Decode(encoding), character, index, length), encoding)"),
    ("Stringable Numbers()", "New(Str.Numbers(Text))"),
    ("Collection UcSplit()", "new(Str.UcSplit(Text))"),
    ("bool Test(object? pattern)", "Str.IsMatchUtf8(pattern, value)"),
    ("bool IsMatch(object? pattern)", "Test(pattern)"),
    ("Stringable Match(string pattern)", "New(Str.MatchUtf8(pattern, value))"),
    ("Collection MatchAll(string pattern)", "new(Str.MatchAllUtf8(pattern, value).Select(bytes => Utf8.GetString(bytes)))"),
    ("Stringable Pipe(Func<Stringable, object?> callback)", "New(EncodePipe(callback))"),
]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    pin = json.loads((ROOT / "tools/upstream.json").read_text(encoding="utf-8"))["commit"]
    code = f"// <auto-generated />\n// Laravel {pin}: src/Illuminate/Support/Stringable.php\n#nullable enable\nusing System.Collections;\nusing System.Text;\n\nnamespace LaravelDotnet.Support;\n\npublic partial class Stringable\n{{\n"
    methods = []
    for signature, expression in METHODS:
        name = re.search(r"(\w+)(?:<[^>]+>)?\(", signature).group(1)
        code += f"    public {signature} => {expression};\n"
        methods.append({"method": name, "php": name[0].lower() + name[1:]})
    for suffix, parameters, predicate in CONDITIONALS:
        prefix = parameters + ", " if parameters else ""
        for result in (False, True):
            name = "When" + suffix + ("Result" if result else "")
            returns = "object" if result else "Stringable"
            callback = "object?" if result else "Stringable?"
            code += f"    public {returns} {name}({prefix}Func<Stringable, bool, {callback}> callback, Func<Stringable, bool, {callback}>? otherwise = null) => Select{'Result' if result else ''}({predicate}, callback, otherwise);\n"
            if not result:
                methods.append({"method": name, "php": "when" + suffix})
    methods.extend({"method": name, "php": name[0].lower() + name[1:]} for name in ["When", "Unless", "Tap", "ToInteger", "ToFloat", "ToBoolean", "Explode", "Split", "ReplaceMatches", "Basename", "ClassBasename", "Dirname", "ParseCallback", "StripTags", "ToHtmlString", "Scan", "Dump", "Encrypt", "Decrypt"])
    code += "}\n"
    outputs = {ROOT / "src/LaravelDotnet/Support/Stringable.Generated.cs": code,
               ROOT / "tools/stringable-methods.json": json.dumps(methods, indent=2) + "\n"}
    for path, expected in outputs.items():
        if args.check:
            if not path.exists() or path.read_text(encoding="utf-8") != expected:
                parser.exit(1, f"Stale generated file: {path.relative_to(ROOT)}\n")
        else:
            path.write_text(expected, encoding="utf-8", newline="\n")
    print(f"{'Checked' if args.check else 'Generated'} {len(METHODS)} Stringable forwarding methods and {len(CONDITIONALS)} conditional helper pairs.")


if __name__ == "__main__":
    main()
