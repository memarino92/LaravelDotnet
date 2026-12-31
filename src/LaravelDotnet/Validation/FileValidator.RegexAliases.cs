namespace LaravelDotnet.Validation;

internal sealed partial class FilePolicy
{
    private static string RegexMessageAlias(string name)
    {
        // Recognized regex names contain ASCII letters and underscores. Laravel
        // preserves internal capitals through Studly, then derives the message key.
        var studly = string.Concat(name.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
        var result = new System.Text.StringBuilder();
        for (var index = 0; index < studly.Length; index++)
        {
            if (index > 0 && studly[index] is >= 'A' and <= 'Z') result.Append('_');
            result.Append(char.ToLowerInvariant(studly[index]));
        }
        return result.ToString();
    }
}
