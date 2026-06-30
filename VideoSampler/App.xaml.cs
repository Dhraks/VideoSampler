using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using VideoSampler.Services;
using VideoSampler.ViewModels;

namespace VideoSampler;

/// <summary>
/// Application entry point. Performs lightweight composition-root wiring of the
/// services and the main window's view model, and installs global crash logging.
/// </summary>
public partial class App : Application
{
    /// <summary>Composes the object graph and shows the main window.</summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Capture any otherwise-unhandled exception so the app never closes silently.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        var infoService = new VideoInfoService();
        var samplerService = new VideoSamplerService();
        var dialogService = new DialogService();

        var viewModel = new MainViewModel(infoService, samplerService, dialogService);

        var window = new MainWindow { DataContext = viewModel };
        MainWindow = window;

        // Warn early if FFmpeg cannot be located (neither bundled nor on PATH).
        if (!FfmpegLocator.AreBinariesPresent())
            dialogService.ShowError(Strings.ErrFfmpegMissing, Constants.AppTitle);

        window.Show();
    }

    /// <summary>Handles exceptions raised on the UI thread: log, inform, and keep running.</summary>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogCrash(e.Exception);
        MessageBox.Show(
            $"An unexpected error occurred:\n\n{e.Exception.Message}\n\nDetails were written to:\n{LogPath}",
            Constants.AppTitle,
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        // Mark as handled so the application stays alive instead of crashing.
        e.Handled = true;
    }

    /// <summary>Handles non-UI-thread exceptions (logging only; the runtime may still terminate).</summary>
    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            LogCrash(ex);
    }

    /// <summary>Absolute path of the crash log file (next to the executable).</summary>
    private static string LogPath => Path.Combine(AppContext.BaseDirectory, "crash.log");

    /// <summary>Appends an exception (with full stack trace) to the crash log.</summary>
    private static void LogCrash(Exception ex)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"--- {DateTime.Now:yyyy-MM-dd HH:mm:ss} ---");
            sb.AppendLine(ex.ToString());
            sb.AppendLine();
            File.AppendAllText(LogPath, sb.ToString());
        }
        catch
        {
            // Never let logging failures mask the original problem.
        }
    }
}
