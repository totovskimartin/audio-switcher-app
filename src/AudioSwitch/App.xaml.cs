using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using AudioSwitch.Shell;
using AudioSwitch.Ui;

namespace AudioSwitch;

public partial class App : Application
{
    private const string MutexName = @"Local\AudioSwitch.Singleton";
    private const string EventName = @"Local\AudioSwitch.Show";

    private Mutex? _mutex;
    private EventWaitHandle? _activate;
    private ShellController? _shell;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ThemeBrushes.Apply(this);
        DispatcherUnhandledException += (_, args) =>
        {
            LogFailure(args.Exception);
            MessageBox.Show(args.Exception.Message, "AudioSwitch", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => LogFailure(args.ExceptionObject as Exception);

        var created = false;
        try
        {
            _mutex = new Mutex(true, MutexName, out created);
        }
        catch (AbandonedMutexException)
        {
            created = true;
        }

        if (!created)
        {
            SignalRunningInstance();
            Shutdown();
            return;
        }

        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        _shell = new ShellController();
        var shell = _shell;
        var activate = _activate;
        var thread = new Thread(() =>
        {
            try
            {
                while (activate.WaitOne())
                {
                    if (shell.IsDisposed) break;
                    Dispatcher.BeginInvoke(shell.ShowFlyout);
                }
            }
            catch (ObjectDisposedException)
            {
                // The event is released when the process exits.
            }
        })
        {
            IsBackground = true,
            Name = "AudioSwitch.Activate"
        };
        thread.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shell?.Dispose();
        _activate?.Dispose();
        if (_mutex is not null)
        {
            try { _mutex.ReleaseMutex(); } catch (ApplicationException) { }
            _mutex.Dispose();
        }

        base.OnExit(e);
    }

    private static void LogFailure(Exception? exception)
    {
        if (exception is null)
            return;
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AudioSwitch");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "crash.log"), DateTime.Now.ToString("s") + " " + exception + Environment.NewLine);
        }
        catch
        {
            // Logging must not take down the tray app.
        }
    }

    private static void SignalRunningInstance()
    {
        for (var attempt = 0; attempt < 15; attempt++)
        {
            try
            {
                using var signal = EventWaitHandle.OpenExisting(EventName);
                signal.Set();
                return;
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                Thread.Sleep(100);
            }
        }
    }
}
