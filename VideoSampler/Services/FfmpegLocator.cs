using System.IO;

namespace VideoSampler.Services;

/// <summary>
/// Resolves the executable paths of <c>ffmpeg</c> and <c>ffprobe</c>.
/// The bundled <c>/ffmpeg/</c> folder takes priority; if the binaries are not
/// found there, the system <c>PATH</c> is searched instead.
/// </summary>
public static class FfmpegLocator
{
    // Resolved once and cached, so the PATH lookup only happens on first use.
    private static readonly Lazy<string> _ffmpegPath =
        new(() => Resolve(Constants.FfmpegExe));

    private static readonly Lazy<string> _ffprobePath =
        new(() => Resolve(Constants.FfprobeExe));

    /// <summary>Path to <c>ffmpeg</c> (bundled if present, otherwise found on PATH).</summary>
    public static string FfmpegPath => _ffmpegPath.Value;

    /// <summary>Path to <c>ffprobe</c> (bundled if present, otherwise found on PATH).</summary>
    public static string FfprobePath => _ffprobePath.Value;

    /// <summary>Absolute path to the bundled <c>ffmpeg.exe</c>, whether or not it exists.</summary>
    private static string BundledFfmpeg =>
        Path.Combine(AppContext.BaseDirectory, Constants.FfmpegFolderName, Constants.FfmpegExe);

    /// <summary>Absolute path to the bundled <c>ffprobe.exe</c>, whether or not it exists.</summary>
    private static string BundledFfprobe =>
        Path.Combine(AppContext.BaseDirectory, Constants.FfmpegFolderName, Constants.FfprobeExe);

    /// <summary>
    /// Returns <see langword="true"/> when both executables can be located,
    /// either in the bundled folder or on the system PATH.
    /// </summary>
    public static bool AreBinariesPresent() =>
        !string.IsNullOrEmpty(FfmpegPath) && !string.IsNullOrEmpty(FfprobePath);

    /// <summary>
    /// Resolves a single executable: prefer the bundled copy, then look it up on PATH.
    /// Returns the bare executable name as a last resort so the OS can still try to
    /// launch it (covers edge cases where PATH resolution differs at launch time).
    /// </summary>
    private static string Resolve(string exeName)
    {
        string bundled = Path.Combine(AppContext.BaseDirectory, Constants.FfmpegFolderName, exeName);
        if (File.Exists(bundled))
            return bundled;

        string? onPath = FindOnPath(exeName);
        if (onPath is not null)
            return onPath;

        // Neither bundled nor explicitly found on PATH.
        return string.Empty;
    }

    /// <summary>Searches each directory in the <c>PATH</c> environment variable for <paramref name="exeName"/>.</summary>
    private static string? FindOnPath(string exeName)
    {
        string? pathVar = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathVar))
            return null;

        foreach (string dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = Path.Combine(dir.Trim(), exeName);
                if (File.Exists(candidate))
                    return candidate;
            }
            catch
            {
                // Ignore malformed PATH entries (illegal characters, etc.).
            }
        }

        return null;
    }
}
