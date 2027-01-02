using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace LaravelDotnet.Tests.Database;

internal sealed class CountingDbConnection(DbConnection inner) : DbConnection
{
    public int ReaderCount { get; private set; }
    public int InsertCount { get; private set; }
    public int ScalarCount { get; private set; }
    public Action<DbCommand>? BeforeNonQuery { get; set; }
    public Action<DbCommand>? BeforeExecute { get; set; }
    [AllowNull] public override string ConnectionString { get => inner.ConnectionString; set => inner.ConnectionString = value; }
    public override string Database => inner.Database;
    public override string DataSource => inner.DataSource;
    public override string ServerVersion => inner.ServerVersion;
    public override ConnectionState State => inner.State;
    public override void Open() => inner.Open();
    public override void Close() => inner.Close();
    public override void ChangeDatabase(string databaseName) => inner.ChangeDatabase(databaseName);
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => inner.BeginTransaction(isolationLevel);
    protected override DbCommand CreateDbCommand() => new CountingCommand(this, inner.CreateCommand());

    private sealed class CountingCommand(CountingDbConnection owner, DbCommand inner) : DbCommand
    {
        [AllowNull] public override string CommandText { get => inner.CommandText; set => inner.CommandText = value; }
        public override int CommandTimeout { get => inner.CommandTimeout; set => inner.CommandTimeout = value; }
        public override CommandType CommandType { get => inner.CommandType; set => inner.CommandType = value; }
        public override bool DesignTimeVisible { get => inner.DesignTimeVisible; set => inner.DesignTimeVisible = value; }
        public override UpdateRowSource UpdatedRowSource { get => inner.UpdatedRowSource; set => inner.UpdatedRowSource = value; }
        protected override DbConnection? DbConnection { get => owner; set => inner.Connection = value is CountingDbConnection proxy ? proxy.Inner : value; }
        protected override DbTransaction? DbTransaction { get => inner.Transaction; set => inner.Transaction = value; }
        protected override DbParameterCollection DbParameterCollection => inner.Parameters;
        public override void Cancel() => inner.Cancel();
        public override int ExecuteNonQuery() { if (CommandText.TrimStart().StartsWith("insert", StringComparison.OrdinalIgnoreCase)) owner.InsertCount++; owner.BeforeExecute?.Invoke(inner); owner.BeforeNonQuery?.Invoke(inner); return inner.ExecuteNonQuery(); }
        public override object? ExecuteScalar() { owner.ScalarCount++; owner.BeforeExecute?.Invoke(inner); return inner.ExecuteScalar(); }
        public override void Prepare() => inner.Prepare();
        protected override DbParameter CreateDbParameter() => inner.CreateParameter();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
        {
            owner.ReaderCount++;
            owner.BeforeExecute?.Invoke(inner);
            return inner.ExecuteReader(behavior);
        }
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }

    private DbConnection Inner => inner;
}
