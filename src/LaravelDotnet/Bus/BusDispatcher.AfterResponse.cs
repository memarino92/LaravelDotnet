using LaravelDotnet.Queue;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LaravelDotnet.Bus;

public sealed partial class BusDispatcher
{
    private bool allowsDispatchingAfterResponses = true;

    public BusDispatcher WithDispatchingAfterResponses() { allowsDispatchingAfterResponses = true; return this; }
    public BusDispatcher WithoutDispatchingAfterResponses() { allowsDispatchingAfterResponses = false; return this; }

    public void DispatchAfterResponse(object command, object? handler = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        // Laravel deliberately ignores an explicit handler when response dispatching
        // is disabled, while keeping handlers on already registered callbacks.
        var selectedHandler = allowsDispatchingAfterResponses ? handler : null;
        var context = services.GetService<QueueDispatchContext>();
        var captured = context?.CaptureHidden();
        void Execute()
        {
            try
            {
                Func<object?> dispatch = () => DispatchSync(command, selectedHandler);
                if (context is null) BatchCallbacks.InvokeAndWait(dispatch, []);
                else context.Run(captured!, () => BatchCallbacks.InvokeAndWait(dispatch, []));
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                if (services.GetService<IQueueExceptionReporter>() is { } reporter) reporter.Report(error);
                else services.GetRequiredService<ILogger<BusDispatcher>>().LogError(error, "After-response command failed.");
            }
        }
        if (allowsDispatchingAfterResponses) services.GetRequiredService<IBatchTermination>().Register(Execute);
        else Execute();
    }
}
