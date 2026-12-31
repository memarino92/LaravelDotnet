using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    internal sealed record TimezoneRule(string Group, string? Country)
    {
        private sealed record Zone(bool Current, string Country);
        private static readonly FrozenDictionary<string, Zone> Zones = LoadZones();
        private static readonly FrozenSet<string> Abbreviations = LoadAbbreviations();
        private static readonly FrozenDictionary<string, int> AbbreviationOffsets = LoadAbbreviationOffsets();
        private static readonly HashSet<string> Regions = new(StringComparer.Ordinal)
        { "AFRICA", "AMERICA", "ANTARCTICA", "ARCTIC", "ASIA", "ATLANTIC", "AUSTRALIA", "EUROPE", "INDIAN", "PACIFIC", "UTC" };

        public static TimezoneRule Parse(string? arguments)
        {
            var parameters = arguments is null ? [] : ParseChoiceFields(arguments);
            return FromParameters(parameters);
        }

        internal static TimezoneRule FromParameters(IReadOnlyList<string?> parameters)
        {
            var group = parameters.Count == 0 ? "ALL" : (parameters[0] ?? "ALL").ToUpperInvariant();
            var country = parameters.Count > 1 ? parameters[1]?.ToUpperInvariant() : null;
            if (group is not ("ALL" or "ALL_WITH_BC" or "PER_COUNTRY") && !Regions.Contains(group))
                throw new ArgumentException($"Unknown timezone group [{group}].");
            if (group == "PER_COUNTRY" && country?.Length != 2)
                throw new ArgumentException("Timezone PER_COUNTRY requires a two-letter country code.");
            return new(group, country);
        }

        public bool Passes(JsonElement value) => value.ValueKind == JsonValueKind.String && PassesIdentifier(value.GetString()!);
        internal bool PassesNative(object? value) => FilePolicy.NativePlain(value) is string identifier && PassesIdentifier(identifier);
        private bool PassesIdentifier(string id)
        {
            if (!Zones.TryGetValue(id, out var zone)) return false;
            if (Group == "ALL_WITH_BC") return true;
            if (Group == "PER_COUNTRY") return zone.Country == Country;
            if (!zone.Current) return false;
            var slash = id.IndexOf('/');
            var region = (slash < 0 ? id : id[..slash]).ToUpperInvariant();
            return Group == "ALL" ? Regions.Contains(region) : region == Group;
        }

        public static bool ContainsIdentifier(string identifier) => Zones.Keys.Contains(identifier, StringComparer.OrdinalIgnoreCase);
        public static bool ContainsAbbreviation(string abbreviation) => Abbreviations.Contains(abbreviation);
        public static int? AbbreviationOffset(string abbreviation) => AbbreviationOffsets.TryGetValue(abbreviation, out var value) ? value : null;

        public static bool TryFixedOffset(string text, out int seconds)
        {
            seconds = 0;
            if (text.StartsWith("GMT", StringComparison.Ordinal)) text = text[3..];
            if (text.Length == 6 && text[3] == ':') text = text.Remove(3, 1);
            if (text.Length != 5 || text[0] is not ('+' or '-')) return false;
            if (!int.TryParse(text.AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var hour) ||
                !int.TryParse(text.AsSpan(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var minute) || minute > 59) return false;
            seconds = (hour * 60 + minute) * 60 * (text[0] == '-' ? -1 : 1);
            return true;
        }

        private static FrozenDictionary<string, int> LoadAbbreviationOffsets()
        {
            using var stream = typeof(JsonValidator).Assembly.GetManifestResourceStream("LaravelDotnet.Validation.TimezoneIdentifiers")
                ?? throw new InvalidOperationException("Embedded timezone metadata is missing.");
            using var document = JsonDocument.Parse(stream);
            return document.RootElement.GetProperty("abbreviationOffsets").EnumerateObject()
                .ToFrozenDictionary(property => property.Name, property => property.Value.GetInt32(), StringComparer.Ordinal);
        }

        private static FrozenSet<string> LoadAbbreviations()
        {
            using var stream = typeof(JsonValidator).Assembly.GetManifestResourceStream("LaravelDotnet.Validation.TimezoneIdentifiers")
                ?? throw new InvalidOperationException("Embedded timezone metadata is missing.");
            using var document = JsonDocument.Parse(stream);
            return document.RootElement.GetProperty("abbreviations").EnumerateArray().Select(value => value.GetString()!).ToFrozenSet(StringComparer.Ordinal);
        }

        private static FrozenDictionary<string, Zone> LoadZones()
        {
            using var stream = typeof(JsonValidator).Assembly.GetManifestResourceStream("LaravelDotnet.Validation.TimezoneIdentifiers")
                ?? throw new InvalidOperationException("Embedded timezone metadata is missing.");
            using var document = JsonDocument.Parse(stream);
            return document.RootElement.GetProperty("zones").EnumerateArray().ToFrozenDictionary(
                zone => zone.GetProperty("id").GetString()!,
                zone => new Zone(zone.GetProperty("current").GetBoolean(), zone.GetProperty("country").GetString()!), StringComparer.Ordinal);
        }
    }
}
