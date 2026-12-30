using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    private sealed record PushFrame(Model Model, PushFrame? Parent);
    private static readonly AsyncLocal<PushFrame?> pushing = new();

    public virtual bool Push(DbConnection connection, DbTransaction? transaction = null) =>
        PushCore(connection, transaction);

    public bool PushQuietly(DbConnection connection, DbTransaction? transaction = null) =>
        WithoutModelEvents(() => Push(connection, transaction));

    private bool PushCore(DbConnection connection, DbTransaction? transaction)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var previous = pushing.Value;
        for (var frame = previous; frame is not null; frame = frame.Parent)
            if (ReferenceEquals(frame.Model, this)) return true;
        pushing.Value = new(this, previous);
        try
        {
            if (!Save(connection, transaction)) return false;
            foreach (var related in relations.Values.ToArray())
            {
                if (related is null) continue;
                var models = related switch
                {
                    Model single => [single],
                    IEnumerable<Model> many => many.ToArray(),
                    _ => throw new InvalidOperationException("Pushing a relationship requires a model or a collection of models.")
                };
                foreach (var model in models)
                {
                    if (model is null) continue;
                    if (!(quietEventDepth > 0 ? model.PushQuietly(connection, transaction) : model.Push(connection, transaction))) return false;
                }
            }
            return true;
        }
        finally { pushing.Value = previous; }
    }
}
