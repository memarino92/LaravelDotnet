using System.Text;

namespace LaravelDotnet.Support;

/// <summary>Observed PHP tag-removal behavior used by word-preserving limits.</summary>
internal static class PhpMarkupText
{
    private enum Mode { Text, Tag, Declaration, Comment, Instruction }
    internal static string Strip(string value)
    {
        var output = new StringBuilder(value.Length);
        var mode = Mode.Text;
        var depth = 0;
        var parentheses = 0;
        var quote = '\0';
        var instructionToken = '\0';
        var xml = false;
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            var previous = index > 0 ? value[index - 1] : '\0';
            var nextIsSpace = index + 1 < value.Length && IsSpace(value[index + 1]);
            if (mode == Mode.Text)
            {
                if (character == '\0') continue;
                if (character == '<' && !nextIsSpace) { mode = Mode.Tag; instructionToken = '<'; }
                else if (character == '>' && depth > 0) depth--;
                else output.Append(character);
            }
            else if (mode == Mode.Comment)
            {
                if (character == '>' && quote == 0 && index >= 2 && previous == '-' && value[index - 2] == '-') mode = Mode.Text;
            }
            else if (mode == Mode.Tag)
            {
                if (character == '<' && quote == 0 && !nextIsSpace) depth++;
                else if (character == '>')
                {
                    if (depth > 0) depth--;
                    else if (quote == 0 && (!xml || previous != '-')) { mode = Mode.Text; xml = false; instructionToken = '>'; }
                }
                else if (character is '\'' or '"') ToggleQuote(ref quote, character);
                else if (character == '!' && previous == '<') { mode = Mode.Declaration; instructionToken = '!'; }
                else if (character == '?' && previous == '<') { mode = Mode.Instruction; parentheses = 0; }
            }
            else if (mode == Mode.Declaration)
            {
                if (character == '>')
                {
                    if (depth > 0) depth--;
                    else if (quote == 0) mode = Mode.Text;
                }
                else if (character is '\'' or '"' && previous != '\\') ToggleQuote(ref quote, character);
                else if (character == '-' && index >= 2 && previous == '-' && value[index - 2] == '!') mode = Mode.Comment;
                else if (character is 'e' or 'E' && index > 6 && value.AsSpan(index - 6, 7).Equals("doctype", StringComparison.OrdinalIgnoreCase)) mode = Mode.Tag;
            }
            else
            {
                if (character is '(' or ')' && instructionToken is not ('\'' or '"'))
                {
                    parentheses += character == '(' ? 1 : -1;
                    instructionToken = character;
                }
                else if (character == '>')
                {
                    if (depth > 0) depth--;
                    else if (quote == 0 && parentheses == 0 && instructionToken != '"' && previous == '?') mode = Mode.Text;
                }
                else if (character is '\'' or '"' && previous != '\\')
                {
                    instructionToken = instructionToken == character ? '\0' : instructionToken == '\\' ? instructionToken : character;
                    ToggleQuote(ref quote, character);
                }
                else if (character is 'l' or 'L' && index > 4 && value.AsSpan(index - 4, 5).Equals("<?xml", StringComparison.OrdinalIgnoreCase)) { mode = Mode.Tag; xml = true; }
            }
        }
        return output.ToString();
    }
    private static bool IsSpace(char value) => value is ' ' or '\t' or '\r' or '\n' or '\v' or '\f';
    private static void ToggleQuote(ref char quote, char value) { if (quote == 0 || quote == value) quote = quote == 0 ? value : '\0'; }
}
