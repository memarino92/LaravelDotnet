using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using LaravelDotnet.Support;

namespace LaravelDotnet.Tests.Queue;

// Real SQLite commands with a read-boundary adapter for a driver's Stringable ID value.
internal sealed class StringableIdConnection(DbConnection inner) : DbConnection
{
    private readonly List<DataTable> tables = [];
    public int ConvertedIds { get; private set; }
    public List<string> Queries { get; } = [];
    [AllowNull] public override string ConnectionString { get => inner.ConnectionString; set => inner.ConnectionString = value; }
    public override string Database => inner.Database;
    public override string DataSource => inner.DataSource;
    public override string ServerVersion => inner.ServerVersion;
    public override ConnectionState State => inner.State;
    public override void Open() => inner.Open();
    public override void Close() => inner.Close();
    public override void ChangeDatabase(string databaseName) => inner.ChangeDatabase(databaseName);
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => inner.BeginTransaction(isolationLevel);
    protected override DbCommand CreateDbCommand() => new StringableCommand(this, inner.CreateCommand());
    private DbConnection Inner => inner;
    protected override void Dispose(bool disposing)
    {
        if (disposing) foreach (var table in tables) table.Dispose();
        base.Dispose(disposing); if (disposing) inner.Dispose();
    }
    private sealed class StringableCommand(StringableIdConnection owner, DbCommand inner) : DbCommand
    {
        [AllowNull] public override string CommandText { get => inner.CommandText; set => inner.CommandText = value; }
        public override int CommandTimeout { get => inner.CommandTimeout; set => inner.CommandTimeout = value; }
        public override CommandType CommandType { get => inner.CommandType; set => inner.CommandType = value; }
        public override bool DesignTimeVisible { get => inner.DesignTimeVisible; set => inner.DesignTimeVisible = value; }
        public override UpdateRowSource UpdatedRowSource { get => inner.UpdatedRowSource; set => inner.UpdatedRowSource = value; }
        protected override DbConnection? DbConnection { get => owner; set => inner.Connection = value is StringableIdConnection proxy ? proxy.Inner : value; }
        protected override DbTransaction? DbTransaction { get => inner.Transaction; set => inner.Transaction = value; }
        protected override DbParameterCollection DbParameterCollection => inner.Parameters;
        public override void Cancel() => inner.Cancel();
        public override int ExecuteNonQuery() => inner.ExecuteNonQuery();
        public override object? ExecuteScalar() => inner.ExecuteScalar();
        public override void Prepare() => inner.Prepare();
        protected override DbParameter CreateDbParameter() => inner.CreateParameter();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
        {
            owner.Queries.Add(CommandText); using var reader = inner.ExecuteReader(behavior); var table = new DataTable(); owner.tables.Add(table);
            for (var ordinal = 0; ordinal < reader.FieldCount; ordinal++) table.Columns.Add(reader.GetName(ordinal), typeof(object));
            while (reader.Read())
            {
                var values = new object[reader.FieldCount]; reader.GetValues(values);
                for (var ordinal = 0; ordinal < values.Length; ordinal++) if (reader.GetName(ordinal) == "id" && values[ordinal] is long and 4) { values[ordinal] = Str.Of("4"); owner.ConvertedIds++; }
                table.Rows.Add(values);
            }
            return table.CreateDataReader();
        }
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }
}
