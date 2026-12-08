using LaravelDotnet.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using PipelineBuilder = LaravelDotnet.Pipeline.Pipeline;
using Xunit;

namespace LaravelDotnet.Tests.Pipeline;

// Laravel tests/Pipeline/PipelineTest.php.
public class PipelineTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenConditionallyAppendsAStage(bool condition)
    {
        string? observed = null;
        var pipeline = PipelineBuilder.Send("foo");
        Assert.Same(pipeline, pipeline.When(condition, p => p.Pipe((input, next) =>
        {
            observed = input;
            return next(input);
        })));
        Assert.Null(observed);
        Assert.Equal("foo", pipeline.ThenReturn());
        Assert.Equal(condition ? "foo" : null, observed);
    }

    [Theory]
    [InlineData(false, "selected")]
    [InlineData(true, "fallback")]
    public void UnlessSelectsTheMatchingConfigurationImmediately(bool condition, string expected)
    {
        var pipeline = PipelineBuilder.Send(10);
        var selected = "";
        Assert.Same(pipeline, pipeline.Unless(condition, _ => selected = "selected", _ => selected = "fallback"));
        Assert.Equal(expected, selected);
    }

    [Fact]
    public void PipesCanReplaceTheDestinationInputAndWrapItsResult()
    {
        var log = new List<string>();
        var result = PipelineBuilder.Send("foo")
            .Through((input, next) => { log.Add(input); return "pipe::" + next("::not_foo::"); })
            .Finally(log.Add)
            .Then(input => { log.Add(input); return "then" + input; });
        Assert.Equal("pipe::then::not_foo::", result);
        Assert.Equal(["foo", "::not_foo::", "foo"], log);
    }

    [Fact]
    public void ThroughReplacesPreviouslyAppendedPipesAndFinallySeesTheOriginalObject()
    {
        var log = new List<int>();
        Pipe<List<int>> append = (input, next) => { input.Add(input.Count + 1); return next(input); };
        var result = PipelineBuilder.Send(log)
            .Pipe((_, _) => throw new InvalidOperationException())
            .Through(append).Pipe(append)
            .Finally(input => input.Add(4))
            .Then(input => { input.Add(3); return input; });
        Assert.Same(log, result);
        Assert.Equal([1, 2, 3, 4], result);
    }

    [Fact]
    public void FinallyRunsOnShortCircuitAndException()
    {
        var finished = 0;
        var pipeline = PipelineBuilder.Send("start").Finally(_ => finished++);
        Assert.Equal("early", pipeline.Through((_, _) => "early").Then(_ => throw new InvalidOperationException()));
        Assert.Throws<InvalidOperationException>(() => pipeline.Through().Then(_ => throw new InvalidOperationException()));
        Assert.Equal(2, finished);
    }

    [Fact]
    public void ResolvesRegisteredObjectsOnlyWhenTheirTurnIsReached()
    {
        using var services = new ServiceCollection().AddTransient<Uppercase>().BuildServiceProvider();
        Assert.Equal("FOO", PipelineBuilder.Send("foo", services).Pipe<Uppercase>().ThenReturn());
        Assert.Equal("foo", PipelineBuilder.Send("foo").Pipe((input, _) => input).Pipe<Uppercase>().ThenReturn());
        Assert.Throws<InvalidOperationException>(() => PipelineBuilder.Send("foo").Pipe<Uppercase>().ThenReturn());
    }

    [Fact]
    public void CallsTheSelectedStageMethodWithItsArgumentsInOrder()
    {
        var stage = new ParameterStage();
        using var services = new ServiceCollection().AddSingleton(stage).BuildServiceProvider();
        var result = PipelineBuilder.Send("foo", services)
            .Pipe<ParameterStage>((pipe, input, next) => pipe.Record(input, next, "one", "two"))
            .ThenReturn();
        Assert.Equal("foo", result);
        Assert.Equal(new[] { "one", "two" }, stage.Parameters);
    }

    private sealed class ParameterStage : IPipe<string>
    {
        public string[] Parameters { get; private set; } = [];
        public string Handle(string value, Func<string, string> next) => throw new InvalidOperationException();
        public string Record(string value, Func<string, string> next, string first, string second)
        {
            Parameters = [first, second];
            return next(value);
        }
    }

    private sealed class Uppercase : IPipe<string>
    {
        public string Handle(string value, Func<string, string> next) => next(value.ToUpperInvariant());
    }
}
