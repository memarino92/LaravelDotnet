using System.Transactions;
using LaravelDotnet.Events;
using Xunit;

namespace LaravelDotnet.Tests.Events;

public class AfterCommitEventTests
{
    private sealed record Order(int Id);

    [Fact]
    public async Task DispatchesImmediatelyWithoutATransaction()
    {
        var events = new EventDispatcher();
        events.Listen<Order>(order => order.Id);
        Assert.Equal(new object?[] { 7 }, await events.DispatchAfterCommitAsync(new Order(7)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task JoinedInnerScopeWaitsForRootCommitAndDropsRolledBackEvents(bool commit)
    {
        var events = new EventDispatcher();
        var calls = new List<int>();
        events.Listen<Order>(order => { Assert.Null(Transaction.Current); calls.Add(order.Id); return order.Id; });
        Task<IReadOnlyList<object?>> pending;
        using (var root = new TransactionScope())
        {
            using (var inner = new TransactionScope())
            {
                pending = events.DispatchAfterCommitAsync(new Order(42));
                inner.Complete();
            }
            Assert.False(pending.IsCompleted);
            Assert.Empty(calls);
            if (commit) root.Complete();
        }
        var results = await pending;
        Assert.Equal(commit ? new object?[] { 42 } : [], results);
        Assert.Equal(commit ? new[] { 42 } : [], calls);
    }

    [Fact]
    public async Task ListenerExceptionsReachTheCallerAfterCommit()
    {
        var events = new EventDispatcher();
        events.Listen<Order>(_ => throw new FormatException());
        Task<IReadOnlyList<object?>> pending;
        using (var scope = new TransactionScope())
        {
            pending = events.DispatchAfterCommitAsync(new Order(1));
            scope.Complete();
        }
        await Assert.ThrowsAsync<FormatException>(() => pending);
    }
}
