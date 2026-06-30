namespace VideoSampler;

/// <summary>
/// Centralised, non-localised constant values used across the application
/// (process names, FFmpeg argument templates, numeric limits and UI text).
/// Keeping them here satisfies the "no hardcoded strings scattered in code" rule.
/// </summary>
internal static class Constants
{
    /// <summary>Sub-folder (relative to the executable) that holds the bundled FFmpeg binaries.</summary>
    public const string FfmpegFolderName = "ffmpeg";

    /// <summary>File name of the FFmpeg encoder executable.</summary>
    public const string FfmpegExe = "ffmpeg.exe";

    /// <summary>File name of the FFprobe metadata probe executable.</summary>
    public const string FfprobeExe = "ffprobe.exe";

    /// <summary>Suffix appended to the input file stem to build the default output name.</summary>
    public const string OutputSuffix = "_sampled";

    /// <summary>Default container/extension for the produced video.</summary>
    public const string OutputExtension = ".mp4";

    // --- Sampling limits -------------------------------------------------

    /// <summary>Minimum allowed sampling interval, in seconds.</summary>
    public const int MinIntervalSeconds = 1;

    /// <summary>Maximum allowed sampling interval, in seconds (1 hour).</summary>
    public const int MaxIntervalSeconds = 3600;

    /// <summary>Default sampling interval, in seconds.</summary>
    public const int DefaultIntervalSeconds = 60;

    /// <summary>Default output frame rate.</summary>
    public const int DefaultOutputFps = 25;

    // --- Encoding settings ----------------------------------------------

    /// <summary>Constant Rate Factor passed to libx264 (lower = better quality / bigger file).</summary>
    public const int Crf = 23;

    /// <summary>libx264 preset controlling the speed/compression trade-off.</summary>
    public const string Preset = "fast";

    /// <summary>
    /// Heuristic factor used to estimate the output file size:
    /// frame_count × resolution_px × this / 1_000_000 → megabytes.
    /// </summary>
    public const double SizeEstimateFactor = 0.1;

    /// <summary>Safety multiplier: warn the user when free disk space is below this × estimate.</summary>
    public const double DiskSafetyMultiplier = 2.0;

    /// <summary>Number of trailing log lines kept in memory / shown on errors.</summary>
    public const int LogTailLines = 5;

    /// <summary>Constant-quality value passed to the NVENC encoder (lower = better quality).</summary>
    public const int NvencCq = 23;

    /// <summary>NVENC preset (p1=fastest … p7=best quality). p5 is a good balance.</summary>
    public const string NvencPreset = "p5";

    /// <summary>CPU H.264 encoder name.</summary>
    public const string EncoderH264Cpu = "libx264";

    /// <summary>CPU H.265 / HEVC encoder name.</summary>
    public const string EncoderHevcCpu = "libx265";

    /// <summary>GPU (NVENC) H.264 encoder name.</summary>
    public const string EncoderH264Gpu = "h264_nvenc";

    /// <summary>GPU (NVENC) H.265 / HEVC encoder name.</summary>
    public const string EncoderHevcGpu = "hevc_nvenc";

    /// <summary>Extra MP4 tag making HEVC streams playable by Apple/QuickTime and most players.</summary>
    public const string HevcMp4Tag = " -tag:v hvc1";

    /// <summary>
    /// CPU FFmpeg argument template. Placeholders: {0}=input, {1}=interval seconds,
    /// {2}=output fps, {3}=encoder, {4}=CRF, {5}=preset, {6}=extra tag, {7}=output.
    /// </summary>
    public const string FfmpegArgsTemplate =
        "-i \"{0}\" -vf \"setpts=PTS/({1}*{2}),fps={2}\" -c:v {3} -crf {4} -preset {5}{6} -an -y \"{7}\"";

    /// <summary>
    /// GPU FFmpeg argument template (NVIDIA NVDEC decode + NVENC encode, frames kept on
    /// the GPU end to end). Placeholders: {0}=input, {1}=interval seconds, {2}=output fps,
    /// {3}=encoder, {4}=NVENC preset, {5}=NVENC cq, {6}=extra tag, {7}=output.
    /// </summary>
    public const string FfmpegArgsTemplateGpu =
        "-hwaccel cuda -hwaccel_output_format cuda -i \"{0}\" -vf \"setpts=PTS/({1}*{2}),fps={2}\" " +
        "-c:v {3} -preset {4} -cq {5}{6} -an -y \"{7}\"";

    /// <summary>FFprobe argument template. Placeholder {0}=input file.</summary>
    public const string FfprobeArgsTemplate =
        "-v quiet -print_format json -show_format -show_streams \"{0}\"";

    /// <summary>Video file extensions accepted by the drop zone / file dialog.</summary>
    public static readonly string[] AcceptedVideoExtensions =
    {
        ".mp4", ".mov", ".mkv", ".avi", ".m4v", ".webm", ".mpg", ".mpeg", ".wmv", ".flv"
    };

    /// <summary>Open-file dialog filter for video files.</summary>
    public const string VideoOpenFilter =
        "Video files|*.mp4;*.mov;*.mkv;*.avi;*.m4v;*.webm;*.mpg;*.mpeg;*.wmv;*.flv|All files|*.*";

    /// <summary>Save-file dialog filter for the produced MP4.</summary>
    public const string VideoSaveFilter = "MP4 video|*.mp4|All files|*.*";

    public const string AppTitle = "VideoSampler";
}

/// <summary>
/// User-facing strings. Centralised so they can later be moved to a RESX /
/// localised resource dictionary without touching the call sites.
/// </summary>
internal static class Strings
{
    public const string DropZonePrompt = "Drop MP4 here or click to browse";
    public const string DropZoneIcon = "🎞";

    public const string ErrFfmpegMissing =
        "ffmpeg.exe / ffprobe.exe were not found in the application's /ffmpeg/ folder.\n" +
        "See README.md for download and installation instructions.";
    public const string ErrNotAFile = "The selected item is not a file.";
    public const string ErrNotAVideo = "The selected file does not look like a supported video.";
    public const string ErrFileNotFound = "Input file not found.";
    public const string ErrProbeFailed = "Cannot read video metadata.";
    public const string ErrOutputNotWritable = "The chosen output location is not writable.";
    public const string ErrNoInput = "Select a valid input video first.";

    public const string WarnLowDiskTitle = "Low disk space";
    public const string WarnLowDiskFormat =
        "Estimated output size is ~{0}. Available free space on the destination drive is {1}.\n\n" +
        "It is recommended to have at least {2} free. Continue anyway?";

    public const string WarnOverwriteTitle = "File already exists";
    public const string WarnOverwriteFormat = "\"{0}\" already exists.\nDo you want to overwrite it?";

    public const string SuccessTitle = "Done";
    public const string SuccessFormat = "Video created successfully.\n\n{0}\nSize: {1}";
    public const string OpenFolder = "Open folder";

    public const string ErrorTitle = "Error";
    public const string FfmpegFailedFormat = "FFmpeg exited with code {0}.\n\nLast lines:\n{1}";
    public const string GpuFallback = "GPU acceleration failed — retrying on CPU…";

    public const string StatusReady = "Ready";
    public const string StatusProbing = "Reading video metadata…";
    public const string StatusProcessing = "Processing…";
    public const string StatusCancelling = "Cancelling…";
    public const string StatusCancelled = "Cancelled";
    public const string StatusDone = "Completed";
    public const string StatusFailed = "Failed";
}
