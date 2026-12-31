namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string Lower(string value) => UnicodeCasing.Convert(value, upper: false);
    public static string Upper(string value) => UnicodeCasing.Convert(value, upper: true);
    public static string Lcfirst(string value) => UnicodeCasing.Convert(value, upper: false, firstOnly: true);
    public static string Ucfirst(string value) => UnicodeCasing.Convert(value, upper: true, firstOnly: true);
}
