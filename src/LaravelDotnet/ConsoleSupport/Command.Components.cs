using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LaravelDotnet.ConsoleSupport;

public partial class Command
{
    private ConsoleComponents? viewComponents;
    public ConsoleComponents OutputComponents() => viewComponents ??= new ConsoleComponents(output, timeProvider: Services?.GetService<TimeProvider>(), basePath: Services?.GetService<IHostEnvironment>()?.ContentRootPath, newLineAware: true) { Input = reader, InputState = input, QuestionCancellation = invocationToken };
}
