using System.Text;

namespace LaravelDotnet.Support;

public static partial class Str
{
    private static readonly Encoding CaseUtf8 = Encoding.GetEncoding(65001, new EncoderReplacementFallback("?"), new DecoderReplacementFallback("?"));
    public static string ConvertCase(string value, StringCaseMode mode = StringCaseMode.Fold) => UnicodeCasing.ConvertCase(value, mode);

    public static byte[] ConvertCase(ReadOnlySpan<byte> value, StringCaseMode mode = StringCaseMode.Fold, Encoding? encoding = null)
    {
        UnicodeCasing.ValidateMode(mode);
        encoding ??= CaseUtf8;
        var converted = UnicodeCasing.ConvertCase(encoding.GetString(value), mode, turkish: encoding.CodePage == 28599);
        return encoding.GetBytes(converted);
    }
}
