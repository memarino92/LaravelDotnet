using System.Text.RegularExpressions;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Text transformations shared by Laravel console view components.</summary>
public static class ConsoleComponentMutators
{
    private static readonly Regex Dynamic = new(@"\[([^\]]+)\]",RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2));
    private static string Text(object? value) => ConsoleTextValue.Read(value,"Component text must be scalar or string-convertible.",nameof(value))??"";
    public static string EnsureDynamicContentIsHighlighted(object? value) => Dynamic.Replace(Text(value),"<options=bold>[$1]</>");
    public static object? EnsureNoPunctuation(object? value)
    {
        var text=Text(value); return EndsWithPunctuation(text)?text[..^1]:value;
    }
    public static object? EnsurePunctuation(object? value)
    {
        var text=Text(value); return EndsWithPunctuation(text)?value:text+".";
    }
    public static object? EnsureRelativePaths(object? value,string? basePath=null) => basePath is null?value:Text(value).Replace(basePath+"/","",StringComparison.Ordinal);
    private static bool EndsWithPunctuation(string value)=>value.Length>0 && value[^1] is '.' or '?' or '!' or ':';
}
