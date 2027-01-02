using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    /// <summary>Returns SQL with escaped binding literals for inspection.</summary>
    public string ToRawSql()
    {
        var sql = ToSql();
        var values = AllBindingValues().ToDictionary(binding => binding.Name, binding => EscapeSqlLiteral(binding.Value), StringComparer.Ordinal);
        const string tokens = """'(?:''|[^'])*'|"(?:""|[^"])*"|\x60(?:\x60\x60|[^\x60])*\x60|\[[^\]]*\]|--[^\r\n]*|/\*[\s\S]*?\*/|@[A-Za-z_][A-Za-z0-9_]*""";
        return Regex.Replace(sql, tokens, match => match.Value.StartsWith('@') && values.TryGetValue(match.Value, out var literal) ? literal : match.Value);
    }

    private static string EscapeSqlLiteral(object? value)
    {
        if (value is null or DBNull) return "null";
        if (value is byte[] bytes) return "x'" + Convert.ToHexStringLower(bytes) + "'";
        if (value is bool boolean) return boolean ? "1" : "0";
        if (value is Enum enumeration) value = Convert.ChangeType(enumeration, Enum.GetUnderlyingType(enumeration.GetType()), CultureInfo.InvariantCulture);
        if (value is sbyte or byte or short or ushort or int or uint or long or ulong)
            return Convert.ToString(value, CultureInfo.InvariantCulture)!;
        if (value is double d)
            return double.IsFinite(d) ? d.ToString("G", CultureInfo.InvariantCulture) : throw new ArgumentException("Non-finite SQL literals are unsupported.");
        if (value is float f)
            return float.IsFinite(f) ? f.ToString("G", CultureInfo.InvariantCulture) : throw new ArgumentException("Non-finite SQL literals are unsupported.");
        var text = value switch
        {
            string s => s,
            char c => c.ToString(),
            decimal number => number.ToString(CultureInfo.InvariantCulture),
            DateTime date => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            DateTimeOffset date => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TimeOnly time => time.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            Guid guid => guid.ToString(),
            _ => throw new ArgumentException("Unsupported SQL literal binding type: " + value.GetType().FullName)
        };
        if (text.Contains('\0')) throw new ArgumentException("Strings containing null bytes require binary bindings.");
        _ = new UTF8Encoding(false, true).GetByteCount(text);
        return "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";
    }
}
