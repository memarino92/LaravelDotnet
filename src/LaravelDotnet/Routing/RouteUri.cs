using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Routing;

public sealed partial class RouteUri
{
    private RouteUri(string template, IReadOnlyDictionary<string, string> bindingFields)
    {
        Template = template;
        BindingFields = bindingFields;
    }

    public string Template { get; }
    public IReadOnlyDictionary<string, string> BindingFields { get; }

    internal RouteUri WithChildBindings(string template, RouteUri? child)
    {
        var fields = new Dictionary<string, string>(BindingFields, StringComparer.Ordinal);
        if (child is not null)
            foreach (var (name, field) in child.BindingFields) fields[name] = field;
        return new RouteUri(template, fields.ToFrozenDictionary(StringComparer.Ordinal));
    }

    public static RouteUri Parse(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        var template = BindingParameter().Replace(uri, match =>
        {
            var name = match.Groups["name"].Value;
            fields[name] = match.Groups["field"].Value;
            return "{" + name + match.Groups["optional"].Value + "}";
        });
        return new RouteUri(template, fields.ToFrozenDictionary(StringComparer.Ordinal));
    }

    // Laravel uses the first field after the colon and retains the optional marker.
    [GeneratedRegex(@"\{(?<name>[a-zA-Z0-9_]*):(?<field>[a-zA-Z0-9_]*)(?::[a-zA-Z0-9_:]*)?(?<optional>\?)?\}")]
    private static partial Regex BindingParameter();
}
