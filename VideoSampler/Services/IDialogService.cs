namespace VideoSampler.Services;

/// <summary>
/// Abstraction over user-facing dialogs and OS shell interactions, so the
/// view model can request them without referencing WPF / Win32 types directly.
/// </summary>
public interface IDialogService
{
    /// <summary>Shows a blocking error message box.</summary>
    void ShowError(string message, string? title = null);

    /// <summary>Shows a Yes/No confirmation and returns the user's choice.</summary>
    bool Confirm(string message, string title);

    /// <summary>
    /// Shows a success dialog offering to open the folder containing
    /// <paramref name="outputPath"/>. Opens Explorer (with the file selected) if accepted.
    /// </summary>
    void ShowSuccessWithOpenFolder(string outputPath, string sizeText);

    /// <summary>Opens an "open file" dialog for a video; returns the path or <see langword="null"/> if cancelled.</summary>
    string? BrowseForInputVideo();

    /// <summary>
    /// Opens a "save file" dialog for the output MP4, pre-populated with
    /// <paramref name="suggestedPath"/>; returns the chosen path or <see langword="null"/>.
    /// </summary>
    string? BrowseForOutputVideo(string suggestedPath);
}
