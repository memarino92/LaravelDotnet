using LaravelDotnet.Cache;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Enables Laravel's optional --isolated command execution contract.</summary>
public interface IIsolatable { }

public partial class Command
{
    protected virtual object? Isolated => false;
    protected virtual int IsolatedExitCode => 0;
    protected virtual ICommandMutex CommandIsolationMutex() => Services?.GetService<ICommandMutex>()
        ?? new CacheCommandMutex(Services?.GetRequiredService<CacheStoreRegistry>()
            ?? throw new InvalidOperationException("Command isolation requires an active service provider."));
    private bool IsolationEnabled => this is IIsolatable && Option("isolated") is not false;
    private async ValueTask<int> ExecuteIsolatedAsync(CancellationToken cancellationToken)
    {
        if(IsolationEnabled && !CommandIsolationMutex().Create(this))
        {
            Comment($"The [{Name}] command is already running.");
            var value=Option("isolated");
            if(value is string text)
            {
                text=text.Trim(' ','\t','\r','\n','\v','\f');
                var match=PhpNumber.NumericPrefix().Match(text);
                if(match.Success && match.Length==text.Length) return unchecked((int)CacheCommandMutex.IntegerSeconds(text));
            }
            else if(value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal)
                return unchecked((int)CacheCommandMutex.IntegerSeconds(value));
            return IsolatedExitCode;
        }
        try {return await HandleAsync(cancellationToken).ConfigureAwait(false);}
        catch(ManuallyFailedException error) {OutputComponents().Error(error.Message); return 1;}
        finally {if(IsolationEnabled) CommandIsolationMutex().Forget(this);}
    }
}
