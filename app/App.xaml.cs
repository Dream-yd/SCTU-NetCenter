using System.Threading;
using System.Windows;

namespace NetCenter;

public partial class App : System.Windows.Application
{
    public bool Demo { get; private set; }
    public bool StartHidden { get; private set; }
    private Mutex? instanceMutex;
    private EventWaitHandle? activate;
    private RegisteredWaitHandle? subscription;
    private bool ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        var key = Environment.GetEnvironmentVariable("NETCENTER_INSTANCE_KEY");
        if (string.IsNullOrWhiteSpace(key)) key = "NetCenterNext";
        Demo = e.Args.Contains("--demo", StringComparer.OrdinalIgnoreCase);
        if (Demo) key += ".Demo";
        StartHidden = !Demo && e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase);
        activate = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + key + ".Open");
        instanceMutex = new Mutex(true, @"Local\" + key, out ownsMutex);
        if (!ownsMutex)
        {
            if (!StartHidden) activate.Set();
            Shutdown(0);
            return;
        }
        base.OnStartup(e);
    }

    internal void ListenForLaunch(Action open)
    {
        subscription = ThreadPool.RegisterWaitForSingleObject(activate!, (_, _) =>
        {
            if (!Dispatcher.HasShutdownStarted) Dispatcher.InvokeAsync(open);
        }, null, Timeout.Infinite, false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        subscription?.Unregister(null);
        activate?.Dispose();
        if (ownsMutex) instanceMutex?.ReleaseMutex();
        instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
