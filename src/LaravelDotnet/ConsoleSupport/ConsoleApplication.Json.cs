using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public sealed partial class ConsoleApplication
{
    private static readonly Regex DescriptionLines = new(@"[\x09-\x0D\x20]*[\r\n][\x09-\x0D\x20]*", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly JsonSerializerOptions DescriptorJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private CommandOptionDefinition[] DescriptorOptions(IConsoleCommand command, bool showHidden)
    {
        var definition = new CommandSignatureDefinition(command.Definition.Name, command.Definition.Arguments, command.Definition.Options.Concat(Definition.Options));
        CommandInputBinder.Bind(definition, [], false);
        return definition.Options.GroupBy(option => option.Name, StringComparer.Ordinal).Select(group => group.Last()).Where(option => showHidden || !option.IsHidden).ToArray();
    }
    private string ProcessedHelp(IConsoleCommand command) => (command.Help.Length > 0 ? command.Help : command.Description)
        .Replace("%command.name%", command.Definition.Name, StringComparison.Ordinal)
        .Replace("%command.full_name%", Invocation + " " + command.Definition.Name, StringComparison.Ordinal)
        .Replace("%command.invocation%", Invocation + " " + command.Definition.Name, StringComparison.Ordinal);

    private string DescribeJson(IConsoleCommand command, bool showHidden) => PhpJson(CommandData(command, showHidden));
    private Dictionary<string, object?> CommandData(IConsoleCommand command, bool showHidden, bool shortForm = false)
    {
        var data = new Dictionary<string, object?> { ["name"] = command.Definition.Name, ["description"] = command.Description };
        if (shortForm) data["usage"] = command.Aliases;
        else
        {
            data["usage"] = new[] { Synopsis(command, false) }.Concat(command.Usages).Concat(command.Aliases).ToArray();
            data["help"] = ProcessedHelp(command);
            var arguments = command.Definition.Arguments.ToDictionary(argument => argument.Name, argument => (object?)new Dictionary<string, object?>
            {
                ["name"] = argument.Name, ["is_required"] = argument.IsRequired, ["is_array"] = argument.IsArray,
                ["description"] = DescriptionLines.Replace(argument.Description, " "), ["default"] = JsonDefault(argument.DefaultValue)
            }, StringComparer.Ordinal);
            var options = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var option in DescriptorOptions(command, showHidden))
            {
                options[option.Name] = OptionData(option, false);
                if (option.IsNegatable) options["no-" + option.Name] = OptionData(option, true);
            }
            data["definition"] = new Dictionary<string, object?> { ["arguments"] = PhpMap(arguments), ["options"] = PhpMap(options) };
        }
        data["hidden"] = command.IsHidden;
        return data;
    }
    private static Dictionary<string, object?> OptionData(CommandOptionDefinition option, bool negated) => new()
    {
        ["name"] = "--" + (negated ? "no-" : "") + option.Name,
        ["shortcut"] = negated || option.Shortcut is null ? "" : "-" + option.Shortcut.Replace("|", "|-", StringComparison.Ordinal),
        ["accept_value"] = !negated && option.AcceptsValue, ["is_value_required"] = !negated && option.IsValueRequired,
        ["is_multiple"] = !negated && option.IsArray, ["is_deprecated"] = false, ["is_hidden"] = option.IsHidden,
        ["description"] = negated ? "Negate the \"--" + option.Name + "\" option" : DescriptionLines.Replace(option.Description, " "),
        ["default"] = negated ? option.DefaultValue is null ? null : !Arr.Truthy(option.DefaultValue) : JsonDefault(option.DefaultValue)
    };
    private static object? JsonDefault(object? value) => value switch
    {
        double.PositiveInfinity or float.PositiveInfinity => "INF",
        _ when Arr.Accessible(value) => PhpMap(Arr.Entries(value!).ToDictionary(pair => pair.Key, pair => JsonDefault(pair.Value))),
        _ => value
    };
    private static object PhpMap(Dictionary<string, object?> map) => map.Keys.Select((key, index) => key == index.ToString(CultureInfo.InvariantCulture)).All(value => value) ? map.Values.ToArray() : map;
    private static string PhpJson(object value)
    {
        var json = JsonSerializer.Serialize(value, DescriptorJson); var result = new StringBuilder();
        for (var index = 0; index < json.Length; index++)
        {
            var current = json[index];
            if (current == '\\' && index + 1 < json.Length)
            {
                result.Append(current).Append(json[++index]);
                if (json[index] == 'u' && index + 4 < json.Length) { result.Append(json.AsSpan(index + 1, 4).ToString().ToLowerInvariant()); index += 4; }
            }
            else if (current == '/') result.Append("\\/");
            else if (current >= 128) result.Append("\\u").Append(((int)current).ToString("x4", CultureInfo.InvariantCulture));
            else result.Append(current);
        }
        return result.ToString();
    }
}
