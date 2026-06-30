using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace VideoSampler.Services;

/// <summary>
/// Progress payload reported by <see cref="VideoSamplerService"/> while FFmpeg runs.
/// </summary>
/// <param name="Percent">Overall completion percentage (0–100).</param>
/// <param name="LogLine">The most recent FFmpeg log line.</param>
/// <param name="Elapsed">Wall-clock time elapsed since processing started.</param>
public readonly record struct SamplingProgress(int Percent, string LogLine, TimeSpan Elapsed);

/// <summary>
/// Describes the parameters of a single resampling job.
/// </summary>
/// <param name="InputPath">Absolute path of the source video.</param>
/// <param name="OutputPath">Absolute path of the file to produce.</param>
/// <param name="IntervalSeconds">Extract one frame every N seconds of source video.</param>
/// <param name="OutputFps">Frame rate of the assembled output video.</param>
/// <param name="SourceDurationSeconds">Duration of the source video, used to compute progress.</param>
/// <param name="UseGpu">When true, try the NVIDIA GPU pipeline (NVDEC/NVENC) first.</param>
/// <param name="UseHevc">When true, encode in H.265 / HEVC instead of H.264.</param>
public sealed record SamplingRequest(
    string InputPath,
    string OutputPath,
    int IntervalSeconds,
    int OutputFps,
    double SourceDurationSeconds,
    bool UseGpu = true,
    bool UseHevc = false);

/// <summary>
/// Thrown when the FFmpeg encoding process fails. <see cref="StderrTail"/> holds
/// the last few stderr lines for display in an error dialog.
/// </summary>
public sealed class VideoSamplingException : Exception
{
    /// <summary>FFmpeg process exit code (or -1 when it never started).</summary>
    public int ExitCode { get; }

    /// <summary>The last lines of FFmpeg's standard error stream.</summary>
    public string StderrTail { get; }

    /// <summary>Creates a new <see cref="VideoSamplingException"/>.</summary>
    public VideoSamplingException(int exitCode, string stderrTail, Exception? inner = null)
        : base(string.Format(Strings.FfmpegFailedFormat, exitCode, stderrTail), inner)
    {
        ExitCode = exitCode;
        StderrTail = stderrTail;
    }
}

/// <summary>
/// Drives <c>ffmpeg.exe</c> as a background subprocess to resample a video,
/// parsing its stderr in real time to report progress and supporting cancellation.
/// </summary>
public sealed class VideoSamplerService
{
    // Matches the "frame=  NNN" counter emitted on FFmpeg progress lines.
    // Progress is measured in output frames (not the output timestamp), because
    // after the timelapse setpts step the output time no longer maps to the source.
    private static readonly Regex FrameRegex = new(
        @"frame=\s*(\d+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Runs the resampling job described by <paramref name="request"/>.
    /// </summary>
    /// <param name="request">The job parameters.</param>
    /// <param name="progress">Receives live progress updates (may be <see langword="null"/>).</param>
    /// <param name="cancellationToken">Cancels the job; the FFmpeg process is killed and the partial output deleted.</param>
    /// <exception cref="VideoSamplingException">Thrown when FFmpeg exits with a non-zero code.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the job is cancelled.</exception>
    public async Task RunAsync(
        SamplingRequest request,
        IProgress<SamplingProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (!FfmpegLocator.AreBinariesPresent())
            throw new VideoSamplingException(-1, Strings.ErrFfmpegMissing);

        // Prefer the GPU pipeline; on failure (e.g. a codec NVDEC can't decode)
        // fall back to the CPU encoder so the job still completes.
        if (request.UseGpu)
        {
            try
            {
                await RunProcessAsync(BuildGpuArguments(request), request, progress, cancellationToken)
                    .ConfigureAwait(false);
                return;
            }
            catch (VideoSamplingException)
            {
                progress?.Report(new SamplingProgress(-1, Strings.GpuFallback, TimeSpan.Zero));
            }
        }

        await RunProcessAsync(BuildCpuArguments(request), request, progress, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Builds the CPU (libx264 / libx265) FFmpeg argument string.</summary>
    private static string BuildCpuArguments(SamplingRequest request) =>
        string.Format(
            CultureInfo.InvariantCulture,
            Constants.FfmpegArgsTemplate,
            request.InputPath,
            request.IntervalSeconds,
            request.OutputFps,
            request.UseHevc ? Constants.EncoderHevcCpu : Constants.EncoderH264Cpu,
            Constants.Crf,
            Constants.Preset,
            request.UseHevc ? Constants.HevcMp4Tag : string.Empty,
            request.OutputPath);

    /// <summary>Builds the GPU (h264_nvenc / hevc_nvenc) FFmpeg argument string.</summary>
    private static string BuildGpuArguments(SamplingRequest request) =>
        string.Format(
            CultureInfo.InvariantCulture,
            Constants.FfmpegArgsTemplateGpu,
            request.InputPath,
            request.IntervalSeconds,
            request.OutputFps,
            request.UseHevc ? Constants.EncoderHevcGpu : Constants.EncoderH264Gpu,
            Constants.NvencPreset,
            Constants.NvencCq,
            request.UseHevc ? Constants.HevcMp4Tag : string.Empty,
            request.OutputPath);

    /// <summary>
    /// Runs a single FFmpeg invocation with the given <paramref name="arguments"/>,
    /// streaming progress and supporting cancellation.
    /// </summary>
    private async Task RunProcessAsync(
        string arguments,
        SamplingRequest request,
        IProgress<SamplingProgress>? progress,
        CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = FfmpegLocator.FfmpegPath,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        var stopwatch = Stopwatch.StartNew();
        var stderrTail = new Queue<string>(Constants.LogTailLines);

        // Expected number of output frames = one frame per interval over the source duration.
        long expectedFrames = request.IntervalSeconds > 0 && request.SourceDurationSeconds > 0
            ? Math.Max(1, (long)Math.Floor(request.SourceDurationSeconds / request.IntervalSeconds))
            : 0;

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };

        // FFmpeg writes progress information to stderr; stdout is drained to avoid deadlocks.
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
                return;

            string line = e.Data;
            lock (stderrTail)
            {
                if (stderrTail.Count >= Constants.LogTailLines)
                    stderrTail.Dequeue();
                stderrTail.Enqueue(line);
            }

            int percent = ComputePercent(line, expectedFrames);
            progress?.Report(new SamplingProgress(percent, line, stopwatch.Elapsed));
        };

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            throw new VideoSamplingException(-1, ex.Message, ex);
        }

        process.BeginErrorReadLine();

        // Drain stdout in the background so the pipe never fills.
        Task stdoutDrain = process.StandardOutput.ReadToEndAsync();

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            KillAndCleanup(process, request.OutputPath);
            throw;
        }

        await stdoutDrain.ConfigureAwait(false);
        stopwatch.Stop();

        if (process.ExitCode != 0)
        {
            string tail;
            lock (stderrTail)
            {
                tail = string.Join(Environment.NewLine, stderrTail);
            }

            // A non-zero exit usually leaves a corrupt/partial file behind.
            TryDelete(request.OutputPath);
            throw new VideoSamplingException(process.ExitCode, tail);
        }

        // Final 100% report so the UI settles on completion.
        progress?.Report(new SamplingProgress(100, Strings.StatusDone, stopwatch.Elapsed));
    }

    /// <summary>
    /// Computes overall progress (0–100) from a FFmpeg "frame=" line and the expected
    /// number of output frames. Returns -1 when the line carries no frame counter, so
    /// the UI keeps its previous value.
    /// </summary>
    private static int ComputePercent(string line, long expectedFrames)
    {
        if (expectedFrames <= 0)
            return -1;

        Match match = FrameRegex.Match(line);
        if (!match.Success)
            return -1; // sentinel: "no progress info in this line" — VM keeps previous value

        long current = long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        double percent = current / (double)expectedFrames * 100.0;

        return (int)Math.Clamp(percent, 0, 100);
    }

    /// <summary>Kills the FFmpeg process (whole tree) and removes the partial output file.</summary>
    private static void KillAndCleanup(Process process, string outputPath)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch
        {
            // Process may have exited between the check and the kill — ignore.
        }

        TryDelete(outputPath);
    }

    /// <summary>Best-effort deletion of an incomplete output file.</summary>
    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Nothing useful to do if the partial file is locked; leave it.
        }
    }
}
