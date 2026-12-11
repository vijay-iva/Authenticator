using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Authenticator.App;

public partial class App : Application
{
    private const string InstanceMutexName = @"Local\IvaAuthenticator.Instance";
    private const string ShowEventName = @"Local\IvaAuthenticator.Show";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _showEvent;
    private MainWindow? _main;

    internal TrayIcon? Tray { get; private set; }

    /// <summary>True once the user chose Exit; until then closing the window only hides it to the tray.</summary>
    internal bool IsExiting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandled;
        base.OnStartup(e);

        // Single instance: a second launch just brings the running one to the front.
        _instanceMutex = new Mutex(initiallyOwned: true, InstanceMutexName, out bool isFirst);
        if (!isFirst)
        {
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); }
            catch (WaitHandleCannotBeOpenedException) { }
            _instanceMutex.Dispose();
            _instanceMutex = null;
            Shutdown();
            return;
        }

        _main = new MainWindow();
        MainWindow = _main;
        Tray = new TrayIcon(_main, ExitApp);

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        ThreadPool.RegisterWaitForSingleObject(_showEvent,
            (_, _) => Dispatcher.BeginInvoke(() => _main.ShowFromTray()), null, Timeout.Infinite, executeOnlyOnce: false);

        bool startHidden = e.Args.Contains(StartupRegistration.MinimizedArg, StringComparer.OrdinalIgnoreCase);
        if (!startHidden) _main.Show();
    }

    internal void ExitApp()
    {
        IsExiting = true;
        _main?.Close();
        Tray?.Dispose();
        Tray = null;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Tray?.Dispose();
        _showEvent?.Dispose();
        if (_instanceMutex is not null)
        {
            _instanceMutex.ReleaseMutex();
            _instanceMutex.Dispose();
        }
        base.OnExit(e);
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IvaAuthenticator");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "error.log"), $"[{DateTime.Now:O}] {e.Exception}\n\n");
        }
        catch (IOException) { }
        MessageBox.Show(e.Exception.GetBaseException().Message, "Authenticator — unexpected error", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
