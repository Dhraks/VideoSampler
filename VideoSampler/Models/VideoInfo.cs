using System.IO;

namespace VideoSampler.Models;

/// <summary>
/// Immutable description of a source video, obtained by probing the file with ffprobe.
/// </summary>
public sealed class VideoInfo
{
    /// <summary>Absolute path of the probed file.</summary>
    public string FilePath { get; }

    /// <summary>File name without the directory part.</summary>
    public string FileName => Path.GetFileName(FilePath);

    /// <summary>Total playback duration of the video.</summary>
    public TimeSpan Duration { get; }

    /// <summary>Pixel width of the (first) video stream.</summary>
    public int Width { get; }

    /// <summary>Pixel height of the (first) video stream.</summary>
    public int Height { get; }

    /// <summary>Average frame rate of the source video, in frames per second.</summary>
    public double Fps { get; }

    /// <summary>Size of the file on disk, in bytes.</summary>
    public long FileSizeBytes { get; }

    /// <summary>Total number of pixels in a single frame (Width × Height).</summary>
    public long ResolutionPixels => (long)Width * Height;

    /// <summary>Total duration expressed in seconds.</summary>
    public double DurationSeconds => Duration.TotalSeconds;

    /// <summary>Creates a new <see cref="VideoInfo"/> instance.</summary>
    public VideoInfo(string filePath, TimeSpan duration, int width, int height, double fps, long fileSizeBytes)
    {
        FilePath = filePath;
        Duration = duration;
        Width = width;
        Height = height;
        Fps = fps;
        FileSizeBytes = fileSizeBytes;
    }

    /// <summary>Resolution formatted as "1920×1080".</summary>
    public string ResolutionText => $"{Width}×{Height}";

    /// <summary>Duration formatted as HH:MM:SS.</summary>
    public string DurationText => Duration.ToString(@"hh\:mm\:ss");

    /// <summary>Frame rate formatted with no more than two decimals (e.g. "29.97 fps").</summary>
    public string FpsText => $"{Fps:0.##} fps";

    /// <summary>Human-readable file size (e.g. "1.4 GB").</summary>
    public string FileSizeText => FormatBytes(FileSizeBytes);

    /// <summary>Formats a byte count into a human-readable string using binary units.</summary>
    public static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value:0.##} {units[unit]}";
    }
}
