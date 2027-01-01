using System.Data.Common;

namespace LaravelDotnet.Queue;

public partial class DatabaseQueue
{
    private readonly Lock popLockGate = new();
    private object? lockForPopping;
    private string? popDriver;

    // Provider adapters can override these boundaries without making the queue own their connection.
    protected virtual string GetDatabaseDriver() => "sqlite";
    protected virtual string GetDatabaseVersion() => database.ServerVersion;
    protected virtual string? GetConfiguredDatabaseVersion() => null;

    protected virtual object GetLockForPopping()
    {
        lock (popLockGate)
        {
            if (lockForPopping is not null) return lockForPopping;
            var driver = GetDatabaseDriver();
            var engine = driver;
            var version = GetConfiguredDatabaseVersion() ?? GetDatabaseVersion();
            if (version.Contains("MariaDB", StringComparison.Ordinal))
            {
                engine = "mariadb";
                var prefix = version.IndexOf("5.5.5-", StringComparison.Ordinal);
                if (prefix >= 0) version = version[(prefix + 6)..];
                version = version.Split('-')[0];
            }
            else if (version.Contains("vitess", StringComparison.Ordinal) || version.Contains("PlanetScale", StringComparison.Ordinal))
            {
                engine = "vitess";
                version = version.Split('-')[0];
            }
            var minimum = engine switch { "mysql" => new Version(8, 0, 1), "mariadb" => new Version(10, 6, 0), "pgsql" => new Version(9, 5, 0), "vitess" => new Version(19, 0, 0), _ => null };
            object selected = minimum is not null && AtLeast(version, minimum) ? "FOR UPDATE SKIP LOCKED"
                : engine == "sqlsrv" ? "with(rowlock,updlock,readpast)" : true;
            popDriver = driver;
            return lockForPopping = selected;
        }
    }

    private static bool AtLeast(string text, Version minimum)
    {
        // PHP version_compare orders prereleases below a final release and patch levels above it.
        static string[] Parts(string value) => System.Text.RegularExpressions.Regex.Split(value, @"[-_+.]+|(?<=[0-9])(?=[^0-9])|(?<=[^0-9])(?=[0-9])").Where(part => part.Length > 0).ToArray();
        static int Rank(string value)
        {
            var forms = new[] { "dev", "alpha", "a", "beta", "b", "RC", "rc", "#N#", "pl", "p" };
            var ranks = new[] { 0, 1, 1, 2, 2, 3, 3, 4, 5, 5 };
            for (var index = 0; index < forms.Length; index++) if (value.StartsWith(forms[index], StringComparison.Ordinal)) return ranks[index];
            return -1;
        }
        var left = Parts(text); var right = Parts(minimum.ToString());
        for (var index = 0; index < Math.Max(left.Length, right.Length); index++)
        {
            var a = index < left.Length ? left[index] : index < right.Length && char.IsAsciiDigit(right[index][0]) ? "0" : "#N#";
            var b = index < right.Length ? right[index] : index < left.Length && char.IsAsciiDigit(left[index][0]) ? "0" : "#N#";
            var aNumeric = System.Numerics.BigInteger.TryParse(a, out var aNumber);
            var bNumeric = System.Numerics.BigInteger.TryParse(b, out var bNumber);
            var compared = aNumeric && bNumeric ? aNumber.CompareTo(bNumber) : Rank(aNumeric ? "#N#" : a).CompareTo(Rank(bNumeric ? "#N#" : b));
            if (compared != 0) return compared > 0;
        }
        return true;
    }

    /// <summary>Build the reservation SELECT, including the provider's cached locking strategy.</summary>
    protected virtual DbCommand CreatePopCommand(string queue, long now, DbTransaction transaction)
    {
        var selectedLock = GetLockForPopping();
        var driver = popDriver ?? GetDatabaseDriver();
        string Quote(string identifier) => driver switch
        {
            "mysql" or "mariadb" or "vitess" => "`" + identifier.Replace("`", "``") + "`",
            "sqlsrv" => "[" + identifier.Replace("]", "]]") + "]",
            _ => "\"" + identifier.Replace("\"", "\"\"") + "\""
        };
        var source = string.Join('.', table.Split('.').Select(Quote));
        var hint = driver == "sqlsrv" ? " " + selectedLock : "";
        var suffix = driver == "sqlite" || driver == "sqlsrv" ? "" : selectedLock is string clause ? " " + clause : " FOR UPDATE";
        var command = database.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"select {(driver == "sqlsrv" ? "top 1 " : "")}* from {source}{hint} where {Quote("queue")} = @queue and (({Quote("reserved_at")} is null and {Quote("available_at")} <= @now) or {Quote("reserved_at")} <= @expired) order by {Quote("id")} asc{(driver == "sqlsrv" ? "" : " limit 1")}{suffix}";
        foreach (var (name, value) in new (string, object)[] { ("@queue", queue), ("@now", now), ("@expired", now - retryAfter) })
        {
            var parameter = command.CreateParameter(); parameter.ParameterName = name; parameter.Value = value; command.Parameters.Add(parameter);
        }
        return command;
    }

    protected virtual DatabaseJobRecord? GetNextAvailableJob(string queue, long now, DbTransaction transaction)
    {
        using var command = CreatePopCommand(GetQueue(queue), now, transaction);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        var row = Enumerable.Range(0, reader.FieldCount).ToDictionary(reader.GetName, index => reader.IsDBNull(index) ? null : reader.GetValue(index));
        return ReadRecord(row);
    }
}
