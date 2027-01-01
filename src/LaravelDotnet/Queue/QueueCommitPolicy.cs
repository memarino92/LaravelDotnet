using System.Reflection;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

internal static class QueueCommitPolicy
{
    internal static bool ShouldDispatchAfterCommit(object command, bool connectionDefault)
    {
        var type = command.GetType();
        var configured = type.GetProperty("AfterCommit", BindingFlags.Public | BindingFlags.Instance)?.GetValue(command)
            ?? type.GetField("AfterCommit", BindingFlags.Public | BindingFlags.Instance)?.GetValue(command);
        return command is IShouldQueueAfterCommit ? configured is not false
            : configured is null ? connectionDefault : Arr.Truthy(configured);
    }
}
