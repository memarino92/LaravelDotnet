namespace LaravelDotnet.Queue.Failed;

public interface IFailedJobProvider
{
    object? Log(string connection, string queue, string payload, Exception exception);
    IReadOnlyList<object?> Ids(string? queue = null);
    IReadOnlyList<FailedJob> All();
    FailedJob? Find(object? id);
    bool Forget(object? id);
    void Flush(double? hours = null, string? queue = null);
    long Prune(DateTimeOffset before);
    long Count(string? connection = null, string? queue = null);
}

public interface ICountableFailedJobProvider { long Count(string? connection = null, string? queue = null); }
public interface IPrunableFailedJobProvider { long Prune(DateTimeOffset before); }
