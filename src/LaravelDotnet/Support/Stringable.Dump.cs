using System.Globalization;
using System.Text;

namespace LaravelDotnet.Support;

public partial class Stringable
{
    public Stringable Dump(params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        object first;
        try { first = Text; }
        catch (DecoderFallbackException) { first = ToBytes(); }
        VarDumper.Dump(first, arguments.Length == 0 ? null : "1");
        for (var index = 0; index < arguments.Length; index++) VarDumper.Dump(arguments[index], (index + 2).ToString(CultureInfo.InvariantCulture));
        return this;
    }
}
