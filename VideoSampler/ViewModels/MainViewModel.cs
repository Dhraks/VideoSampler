using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VideoSampler.Models;
using VideoSampler.Services;

namespace VideoSampler.ViewModels;

/// <summary>
/// Primary view model coordinating input selection, sampling parameters,
/// the live output estimate and the FFmpeg processing lifecycle.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly VideoInfoService _infoService;
    private readonly VideoSamplerService _samplerService;
    private readonly IDialogService _dialogService;

    private CancellationTokenSource? _cts;

    /// <summary>Selectable output frame rates shown in the combo box.</summary>
    public IReadOnlyList<int> OutputFpsOptions { get; } = new[] { 1, 5, 10, 25 };

    /// <summary>Rolling buffer of log lines shown in the log box.</summary>
    public ObservableCollection<string> LogLines { get; } = new();

    /// <summary>Creates a new <see cref="MainViewModel"/> with the given service dependencies.</summary>
    public MainViewModel(
        VideoInfoService infoService,
        VideoSamplerService samplerService,
        IDialogService dialogService)
    {
        _infoService = infoService;
        _samplerService = samplerService;
        _dialogService = dialogService;
    }

    // --- Bindable state --------------------------------------------------

    /// <summary>Absolute path of the selected input video, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string? _inputPath;

    /// <summary>Probed metadata of the selected input video, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVideoInfo))]
    private VideoInfo? _videoInfo;

    /// <summary>Sampling interval: extract one frame every N seconds.</summary>
    [ObservableProperty]
    private int _intervalSeconds = Constants.DefaultIntervalSeconds;

    /// <summary>Frame rate of the assembled output video.</summary>
    [ObservableProperty]
    private int _outputFps = Constants.DefaultOutputFps;

    /// <summary>
    /// When true, use the NVIDIA GPU pipeline (NVDEC decode + NVENC encode),
    /// falling back to the CPU encoder automatically if it fails.
    /// </summary>
    [ObservableProperty]
    private bool _useGpu = true;

    /// <summary>When true, encode the output in H.265 / HEVC (smaller files) instead of H.264.</summary>
    [ObservableProperty]
    private bool _useHevc;

    /// <summary>Destination path for the produced MP4.</summary>
    [ObservableProperty]
    private string? _outputPath;

    /// <summary>Current overall progress (0–100).</summary>
    [ObservableProperty]
    private int _progress;

    /// <summary>Short status line shown next to the progress bar.</summary>
    [ObservableProperty]
    private string _statusText = Strings.StatusReady;

    /// <summary>Validation / error message shown under the drop zone (empty when none).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _errorText = string.Empty;

    /// <summary>Human-readable elapsed time, e.g. "00:12".</summary>
    [ObservableProperty]
    private string _elapsedTime = "00:00";

    /// <summary>Human-readable estimated remaining time, e.g. "~01:45".</summary>
    [ObservableProperty]
    private string _estimatedRemaining = "--:--";

    /// <summary>Live "→ Output: …" preview line under the sampling parameters.</summary>
    [ObservableProperty]
    private string _outputPreview = string.Empty;

    /// <summary>Whether a sampling job is currently running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private bool _isProcessing;

    // --- Derived state ---------------------------------------------------

    /// <summary>True when a valid input path is set.</summary>
    public bool HasInput => !string.IsNullOrWhiteSpace(InputPath);

    /// <summary>True when input metadata has been successfully probed.</summary>
    public bool HasVideoInfo => VideoInfo is not null;

    /// <summary>True when there is a validation error to display.</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorText);

    /// <summary>
    /// True when a job can be started: input probed, output set, and nothing running.
    /// </summary>
    public bool CanStart =>
        !IsProcessing &&
        VideoInfo is not null &&
        !string.IsNullOrWhiteSpace(OutputPath);

    // --- Property change reactions --------------------------------------

    partial void OnIntervalSecondsChanged(int value)
    {
        // Keep the value within the documented slider range.
        int clamped = Math.Clamp(value, Constants.MinIntervalSeconds, Constants.MaxIntervalSeconds);
        if (clamped != value)
        {
            IntervalSeconds = clamped;
            return; // setter re-enters with the clamped value
        }

        UpdatePreview();
    }

    partial void OnOutputFpsChanged(int value) => UpdatePreview();

    partial void OnVideoInfoChanged(VideoInfo? value)
    {
        UpdatePreview();
        OnPropertyChanged(nameof(CanStart));
        StartCommand.NotifyCanExecuteChanged();
    }

    partial void OnOutputPathChanged(string? value)
    {
        OnPropertyChanged(nameof(CanStart));
        StartCommand.NotifyCanExecuteChanged();
    }

    // --- Input handling --------------------------------------------------

    /// <summary>Opens a file dialog to choose the input video.</summary>
    [RelayCommand]
    private async Task BrowseInputAsync()
    {
        string? path = _dialogService.BrowseForInputVideo();
        if (path is not null)
            await LoadInputAsync(path).ConfigureAwait(false);
    }

    /// <summary>
    /// Validates and loads <paramref name="path"/> as the input video, probing its metadata.
    /// Used by both the browse command and the drag-and-drop handler.
    /// </summary>
    public async Task LoadInputAsync(string path)
    {
        ErrorText = string.Empty;

        if (!File.Exists(path))
        {
            ErrorText = Strings.ErrFileNotFound;
            return;
        }

        if (!IsAcceptedVideo(path))
        {
            ErrorText = Strings.ErrNotAVideo;
            return;
        }

        InputPath = path;
        StatusText = Strings.StatusProbing;

        try
        {
            VideoInfo info = await _infoService.ProbeAsync(path).ConfigureAwait(true);
            VideoInfo = info;
            OutputPath = BuildDefaultOutputPath(path);
            StatusText = Strings.StatusReady;
        }
        catch (VideoProbeException ex)
        {
            VideoInfo = null;
            ErrorText = ex.Message;
            StatusText = Strings.StatusReady;
            _dialogService.ShowError(ex.Message, Strings.ErrProbeFailed);
        }
    }

    /// <summary>Opens a save-file dialog to change the output destination.</summary>
    [RelayCommand]
    private void BrowseOutput()
    {
        string suggested = OutputPath
            ?? (InputPath is not null ? BuildDefaultOutputPath(InputPath) : string.Empty);

        string? chosen = _dialogService.BrowseForOutputVideo(suggested);
        if (chosen is not null)
            OutputPath = chosen;
    }

    // --- Start / cancel --------------------------------------------------

    /// <summary>Starts the resampling job.</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        if (VideoInfo is null || string.IsNullOrWhiteSpace(OutputPath))
        {
            _dialogService.ShowError(Strings.ErrNoInput);
            return;
        }

        if (!ValidateOutputWritable(OutputPath))
            return;

        if (File.Exists(OutputPath) &&
            !_dialogService.Confirm(
                string.Format(Strings.WarnOverwriteFormat, OutputPath),
                Strings.WarnOverwriteTitle))
        {
            return;
        }

        if (!ConfirmDiskSpace(OutputPath))
            return;

        ResetProgressUi();
        IsProcessing = true;
        StatusText = Strings.StatusProcessing;

        _cts = new CancellationTokenSource();

        var request = new SamplingRequest(
            VideoInfo.FilePath,
            OutputPath,
            IntervalSeconds,
            OutputFps,
            VideoInfo.DurationSeconds,
            UseGpu,
            UseHevc);

        var progress = new Progress<SamplingProgress>(OnProgress);

        try
        {
            await _samplerService.RunAsync(request, progress, _cts.Token).ConfigureAwait(true);

            Progress = 100;
            StatusText = Strings.StatusDone;
            AppendLog(Strings.StatusDone);

            long size = File.Exists(OutputPath) ? new FileInfo(OutputPath).Length : 0;
            _dialogService.ShowSuccessWithOpenFolder(OutputPath, VideoInfo.FormatBytes(size));
        }
        catch (OperationCanceledException)
        {
            StatusText = Strings.StatusCancelled;
            AppendLog(Strings.StatusCancelled);
        }
        catch (VideoSamplingException ex)
        {
            StatusText = Strings.StatusFailed;
            AppendLog(Strings.StatusFailed);
            _dialogService.ShowError(ex.Message, Strings.ErrorTitle);
        }
        finally
        {
            IsProcessing = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    /// <summary>Cancels the running job (only available while processing).</summary>
    [RelayCommand(CanExecute = nameof(IsProcessing))]
    private void Cancel()
    {
        if (_cts is { IsCancellationRequested: false })
        {
            StatusText = Strings.StatusCancelling;
            _cts.Cancel();
        }
    }

    // --- Helpers ---------------------------------------------------------

    /// <summary>Handles a progress report from the sampler service on the UI thread.</summary>
    private void OnProgress(SamplingProgress p)
    {
        if (p.Percent >= 0)
            Progress = p.Percent;

        ElapsedTime = FormatShort(p.Elapsed);
        EstimatedRemaining = EstimateRemaining(p.Elapsed, Progress);

        if (!string.IsNullOrWhiteSpace(p.LogLine))
            AppendLog(p.LogLine);
    }

    /// <summary>Appends a line to the rolling log, trimming to the visible tail.</summary>
    private void AppendLog(string line)
    {
        const int maxLines = 200; // keep memory bounded; the UI auto-scrolls to the end
        LogLines.Add(line);
        while (LogLines.Count > maxLines)
            LogLines.RemoveAt(0);
    }

    /// <summary>Recomputes the "→ Output: …" preview from the current parameters.</summary>
    private void UpdatePreview()
    {
        if (VideoInfo is null || VideoInfo.DurationSeconds <= 0)
        {
            OutputPreview = string.Empty;
            return;
        }

        int interval = Math.Max(IntervalSeconds, Constants.MinIntervalSeconds);
        long frameCount = (long)Math.Floor(VideoInfo.DurationSeconds / interval);
        if (frameCount < 1)
            frameCount = 1;

        double outDurationSeconds = OutputFps > 0 ? frameCount / (double)OutputFps : 0;
        double estimateMb = frameCount * VideoInfo.ResolutionPixels * Constants.SizeEstimateFactor / 1_000_000.0;

        OutputPreview =
            $"→ Output: {frameCount:n0} frames · duration {FormatDuration(outDurationSeconds)} · ~{estimateMb:n0} MB";
    }

    /// <summary>Resets all progress-related UI fields to their initial values.</summary>
    private void ResetProgressUi()
    {
        Progress = 0;
        ElapsedTime = "00:00";
        EstimatedRemaining = "--:--";
        LogLines.Clear();
        ErrorText = string.Empty;
    }

    /// <summary>Returns true when <paramref name="path"/> has a supported video extension.</summary>
    private static bool IsAcceptedVideo(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return Array.IndexOf(Constants.AcceptedVideoExtensions, ext) >= 0;
    }

    /// <summary>Builds the default "same folder, _sampled suffix" output path.</summary>
    private static string BuildDefaultOutputPath(string inputPath)
    {
        string dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        string stem = Path.GetFileNameWithoutExtension(inputPath);
        return Path.Combine(dir, $"{stem}{Constants.OutputSuffix}{Constants.OutputExtension}");
    }

    /// <summary>Checks that the output directory exists and is writable, warning the user otherwise.</summary>
    private bool ValidateOutputWritable(string outputPath)
    {
        try
        {
            string? dir = Path.GetDirectoryName(outputPath);
            if (string.IsNullOrEmpty(dir))
            {
                _dialogService.ShowError(Strings.ErrOutputNotWritable);
                return false;
            }

            Directory.CreateDirectory(dir);

            // Probe writability with a temporary file.
            string probe = Path.Combine(dir, $".vs_write_{Guid.NewGuid():N}.tmp");
            using (File.Create(probe)) { }
            File.Delete(probe);
            return true;
        }
        catch
        {
            _dialogService.ShowError(Strings.ErrOutputNotWritable);
            return false;
        }
    }

    /// <summary>
    /// Estimates required disk space and warns when free space is below the safety multiple.
    /// Returns true to continue, false to abort.
    /// </summary>
    private bool ConfirmDiskSpace(string outputPath)
    {
        if (VideoInfo is null)
            return true;

        try
        {
            int interval = Math.Max(IntervalSeconds, Constants.MinIntervalSeconds);
            long frameCount = Math.Max(1, (long)Math.Floor(VideoInfo.DurationSeconds / interval));
            double estimateBytes = frameCount * VideoInfo.ResolutionPixels * Constants.SizeEstimateFactor;
            double requiredBytes = estimateBytes * Constants.DiskSafetyMultiplier;

            string? root = Path.GetPathRoot(Path.GetFullPath(outputPath));
            if (string.IsNullOrEmpty(root))
                return true;

            var drive = new DriveInfo(root);
            if (!drive.IsReady)
                return true;

            if (drive.AvailableFreeSpace < requiredBytes)
            {
                return _dialogService.Confirm(
                    string.Format(
                        Strings.WarnLowDiskFormat,
                        VideoInfo.FormatBytes((long)estimateBytes),
                        VideoInfo.FormatBytes(drive.AvailableFreeSpace),
                        VideoInfo.FormatBytes((long)requiredBytes)),
                    Strings.WarnLowDiskTitle);
            }
        }
        catch
        {
            // If the space check fails we don't block the user.
        }

        return true;
    }

    /// <summary>Estimates remaining time from elapsed time and percent complete.</summary>
    private static string EstimateRemaining(TimeSpan elapsed, int percent)
    {
        if (percent <= 0 || percent >= 100)
            return percent >= 100 ? "00:00" : "--:--";

        double totalSeconds = elapsed.TotalSeconds / (percent / 100.0);
        double remaining = Math.Max(0, totalSeconds - elapsed.TotalSeconds);
        return "~" + FormatShort(TimeSpan.FromSeconds(remaining));
    }

    /// <summary>Formats a timespan as MM:SS (or HH:MM:SS beyond an hour).</summary>
    private static string FormatShort(TimeSpan ts) =>
        ts.TotalHours >= 1 ? ts.ToString(@"hh\:mm\:ss") : ts.ToString(@"mm\:ss");

    /// <summary>Formats a duration in seconds as "8 min 00 s" style text.</summary>
    private static string FormatDuration(double seconds)
    {
        var ts = TimeSpan.FromSeconds(seconds);
        if (ts.TotalHours >= 1)
            return $"{(int)ts.TotalHours} h {ts.Minutes:00} min {ts.Seconds:00} s";
        if (ts.TotalMinutes >= 1)
            return $"{ts.Minutes} min {ts.Seconds:00} s";
        return $"{ts.Seconds} s";
    }
}
