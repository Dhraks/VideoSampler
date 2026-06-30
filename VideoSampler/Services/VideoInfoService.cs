using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using VideoSampler.Models;

namespace VideoSampler.Services;

/// <summary>
/// Thrown when video metadata cannot be retrieved or parsed.
/// </summary>
public sealed class VideoProbeException : Exception
{
    /// <summary>Creates a new <see cref="VideoProbeException"/>.</summary>
    public VideoProbeException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// Reads duration, resolution and frame-rate information from a video file by
/// invoking <c>ffprobe.exe</c> and parsing its JSON output.
/// </summary>
public sealed class VideoInfoService
{
    /// <summary>
    /// Probes <paramref name="filePath"/> and returns the parsed <see cref="VideoInfo"/>.
    /// </summary>
    /// <param name="filePath">Absolute path of the video file to probe.</param>
    /// <param name="cancellationToken">Token used to abort the probe.</param>
    /// <exception cref="VideoProbeException">Thrown when probing or parsing fails.</exception>
    public async Task<VideoInfo> ProbeAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath))
            throw new VideoProbeException(Strings.ErrFileNotFound);

        if (!FfmpegLocator.AreBinariesPresent())
            throw new VideoProbeException(Strings.ErrFfmpegMissing);

        string json = await RunFfprobeAsync(filePath, cancellationToken).ConfigureAwait(false);

        try
        {
            return Parse(filePath, json);
        }
        catch (Exception ex) when (ex is not VideoProbeException)
        {
            throw new VideoProbeException(Strings.ErrProbeFailed, ex);
        }
    }

    /// <summary>Launches ffprobe and captures its standard output.</summary>
    private static async Task<string> RunFfprobeAsync(string filePath, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = FfmpegLocator.FfprobePath,
            Arguments = string.Format(CultureInfo.InvariantCulture, Constants.FfprobeArgsTemplate, filePath),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var process = new Process { StartInfo = psi };

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            throw new VideoProbeException(Strings.ErrProbeFailed, ex);
        }

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        string stdout = await stdoutTask.ConfigureAwait(false);
        string stderr = await stderrTask.ConfigureAwait(false);

        if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(stdout))
        {
            string detail = string.IsNullOrWhiteSpace(stderr) ? string.Empty : $"\n{stderr.Trim()}";
            throw new VideoProbeException($"{Strings.ErrProbeFailed}{detail}");
        }

        return stdout;
    }

    /// <summary>Parses the ffprobe JSON document into a <see cref="VideoInfo"/>.</summary>
    private static VideoInfo Parse(string filePath, string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        if (!root.TryGetProperty("streams", out JsonElement streams) ||
            streams.ValueKind != JsonValueKind.Array)
        {
            throw new VideoProbeException(Strings.ErrProbeFailed);
        }

        JsonElement? videoStream = null;
        foreach (JsonElement stream in streams.EnumerateArray())
        {
            if (stream.TryGetProperty("codec_type", out JsonElement codecType) &&
                codecType.GetString() == "video")
            {
                videoStream = stream;
                break;
            }
        }

        if (videoStream is null)
            throw new VideoProbeException(Strings.ErrProbeFailed);

        JsonElement vs = videoStream.Value;

        int width = vs.TryGetProperty("width", out JsonElement w) ? w.GetInt32() : 0;
        int height = vs.TryGetProperty("height", out JsonElement h) ? h.GetInt32() : 0;
        double fps = ParseFrameRate(vs);

        // Duration may live on the stream or, more reliably, on the format object.
        double durationSeconds = 0;
        if (root.TryGetProperty("format", out JsonElement format))
        {
            if (format.TryGetProperty("duration", out JsonElement durEl) &&
                double.TryParse(durEl.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double fmtDur))
            {
                durationSeconds = fmtDur;
            }
        }

        if (durationSeconds <= 0 &&
            vs.TryGetProperty("duration", out JsonElement streamDur) &&
            double.TryParse(streamDur.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double sDur))
        {
            durationSeconds = sDur;
        }

        long fileSize = new FileInfo(filePath).Length;

        return new VideoInfo(
            filePath,
            TimeSpan.FromSeconds(durationSeconds),
            width,
            height,
            fps,
            fileSize);
    }

    /// <summary>
    /// Parses a frame rate expressed as the FFmpeg "num/den" fraction
    /// (e.g. "30000/1001"). Prefers <c>avg_frame_rate</c>, falls back to <c>r_frame_rate</c>.
    /// </summary>
    private static double ParseFrameRate(JsonElement videoStream)
    {
        foreach (string key in new[] { "avg_frame_rate", "r_frame_rate" })
        {
            if (videoStream.TryGetProperty(key, out JsonElement el))
            {
                string? raw = el.GetString();
                double parsed = ParseFraction(raw);
                if (parsed > 0)
                    return parsed;
            }
        }

        return 0;
    }

    /// <summary>Parses a "numerator/denominator" string into a double, guarding against zero.</summary>
    private static double ParseFraction(string? fraction)
    {
        if (string.IsNullOrWhiteSpace(fraction))
            return 0;

        string[] parts = fraction.Split('/');
        if (parts.Length == 2 &&
            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double num) &&
            double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double den) &&
            den != 0)
        {
            return num / den;
        }

        return double.TryParse(fraction, NumberStyles.Float, CultureInfo.InvariantCulture, out double single)
            ? single
            : 0;
    }
}
