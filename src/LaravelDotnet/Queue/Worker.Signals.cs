using System.Runtime.InteropServices;
using LaravelDotnet.Queue.Events;

namespace LaravelDotnet.Queue;

public partial class Worker
{
    public void Pause(WorkerOptions? options = null, string? connectionName = null, string? queues = null)
    {
        Paused = true; events.DispatchEvent(new WorkerPausing(connectionName, queues, options));
    }

    public void Resume(WorkerOptions? options = null, string? connectionName = null, string? queues = null)
    {
        Paused = false; events.DispatchEvent(new WorkerResuming(connectionName, queues, options));
    }

    /// <summary>Register process-wide Unix worker signals until the returned subscription is disposed.</summary>
    public IDisposable ListenForSignals(string? connectionName = null, string? queues = null, WorkerOptions? options = null)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Windows worker hosts use daemon cancellation.");
        if (OperatingSystem.IsBrowser() || !(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsFreeBSD()))
            throw new PlatformNotSupportedException("Worker process signals require Linux, macOS or FreeBSD. Hosts can use daemon cancellation on other platforms.");
        return RegisterSignals(connectionName, queues, options, (signal, callback) => PosixSignalRegistration.Create(signal, callback),
            OperatingSystem.IsLinux() ? 12 : 31, PosixSignal.SIGCONT);
    }

    internal IDisposable RegisterSignals(string? connectionName, string? queues, WorkerOptions? options,
        Func<PosixSignal, Action<PosixSignalContext>, IDisposable> register, int userSignal, PosixSignal continueSignal)
    {
        var subscription = new SignalSubscription(error => reporter.Report(error));
        try
        {
            foreach (var (signal, number) in new[] { (PosixSignal.SIGQUIT, 3), (PosixSignal.SIGTERM, 15), (PosixSignal.SIGINT, 2) })
                subscription.Add(register(signal, context => subscription.Dispatch(context, () => Interrupt(number, options, connectionName, queues))));
            subscription.Add(register((PosixSignal)userSignal, context => subscription.Dispatch(context, () => Pause(options, connectionName, queues))));
            subscription.Add(register(continueSignal, context => subscription.Dispatch(context, () => Resume(options, connectionName, queues))));
            return subscription;
        }
        catch { subscription.Dispose(); throw; }
    }

    private sealed class SignalSubscription(Action<Exception> report) : IDisposable
    {
        private readonly Lock gate = new();
        private readonly List<IDisposable> registrations = [];
        private bool disposed;
        internal void Add(IDisposable registration) => registrations.Add(registration);
        internal void Dispatch(PosixSignalContext context, Action action)
        {
            lock (gate)
            {
                if (disposed) return;
                context.Cancel = true;
                try { action(); } catch (Exception error) { report(error); }
            }
        }
        public void Dispose()
        {
            IDisposable[] owned;
            lock (gate) { if (disposed) return; disposed = true; owned = registrations.ToArray(); registrations.Clear(); }
            List<Exception>? failures = null;
            foreach (var registration in owned.Reverse())
                try { registration.Dispose(); } catch (Exception error) { (failures ??= []).Add(error); }
            if (failures is not null) throw new AggregateException("Worker signal unregistration failed.", failures);
        }
    }
}
