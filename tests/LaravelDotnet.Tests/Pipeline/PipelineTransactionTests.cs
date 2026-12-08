using System.Transactions;
using LaravelDotnet.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using PipelineBuilder = LaravelDotnet.Pipeline.Pipeline;
using Xunit;

namespace LaravelDotnet.Tests.Pipeline;

public class PipelineTransactionTests
{
    [Fact]
    public void RequiresAProviderOnlyWhenTransactionsAreEnabled()
    {
        var pipeline = PipelineBuilder.Send("data").WithinTransaction();
        Assert.Throws<InvalidOperationException>(() => pipeline.ThenReturn());
        Assert.Equal("data", pipeline.WithoutTransaction().ThenReturn());
    }

    [Theory]
    [InlineData(false, TransactionStatus.Committed)]
    [InlineData(true, TransactionStatus.Aborted)]
    public void WrapsStagesAndDestinationAndFinishesBeforeFinally(bool fail, TransactionStatus expected)
    {
        using var services = new ServiceCollection().AddSingleton<IPipelineTransaction, AmbientPipelineTransaction>().BuildServiceProvider();
        TransactionStatus? outcome = null;
        var pipeline = PipelineBuilder.Send("data", services).WithinTransaction()
            .Pipe((input, next) =>
            {
                var transaction = Assert.IsAssignableFrom<Transaction>(Transaction.Current);
                transaction.TransactionCompleted += (_, args) => outcome = args.Transaction!.TransactionInformation.Status;
                return next(input);
            })
            .Finally(_ =>
            {
                Assert.Null(Transaction.Current);
                Assert.Equal(expected, outcome);
            });
        if (fail) Assert.Throws<FormatException>(() => pipeline.Then(_ => throw new FormatException()));
        else Assert.Equal("data", pipeline.Then(input => Transaction.Current is null ? "outside" : input));
    }

    [Fact]
    public void ResolvesANamedTransactionService()
    {
        using var services = new ServiceCollection().AddKeyedSingleton<IPipelineTransaction, AmbientPipelineTransaction>("orders")
            .BuildServiceProvider();
        Assert.True(PipelineBuilder.Send(false, services).WithinTransaction("orders").Then(_ => Transaction.Current is not null));
    }
}
