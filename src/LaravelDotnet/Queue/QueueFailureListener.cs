using LaravelDotnet.Events;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

internal sealed class QueueFailureListener
{
    internal QueueFailureListener(IServiceProvider services, EventDispatcher events)
    {
        events.Listen<Events.JobAttempted>(attempted => services.GetRequiredService<LaravelDotnet.Support.DeferredCallbackCompletion>().AfterJob(attempted));
        if (services.GetService<IServiceProviderIsService>()?.IsService(typeof(Failed.IFailedJobProvider)) == true)
            events.Listen<Events.JobFailed>(failure => { services.GetRequiredService<Failed.IFailedJobProvider>().Log(failure.ConnectionName ?? "sync", failure.Job.Queue ?? "default", failure.Job.RawBody, failure.Exception); });
    }
}
