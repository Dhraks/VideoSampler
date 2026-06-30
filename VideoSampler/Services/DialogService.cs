using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace VideoSampler.Services;

/// <summary>
/// WPF / Win32 implementation of <see cref="IDialogService"/>.
/// </summary>
public sealed class DialogService : IDialogService
{
    /// <inheritdoc />
    public void ShowError(string message, string? title = null) =>
        MessageBox.Show(message, title ?? Strings.ErrorTitle, MessageBoxButton.OK, MessageBoxImage.Error);

    /// <inheritdoc />
    public bool Confirm(string message, string title) =>
        MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    /// <inheritdoc />
    public void ShowSuccessWithOpenFolder(string outputPath, string sizeText)
    {
        MessageBoxResult result = MessageBox.Show(
            string.Format(Strings.SuccessFormat, outputPath, sizeText),
            Strings.SuccessTitle,
            MessageBoxButton.OKCancel,
            MessageBoxImage.Information);

        // OK == "Open folder" here; the OK button is relabelled conceptually in the message.
        if (result == MessageBoxResult.OK)
            OpenContainingFolder(outputPath);
    }

    /// <inheritdoc />
    public string? BrowseForInputVideo()
    {
        var dialog = new OpenFileDialog
        {
            Title = Strings.DropZonePrompt,
            Filter = Constants.VideoOpenFilter,
            CheckFileExists = true,
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public string? BrowseForOutputVideo(string suggestedPath)
    {
        var dialog = new SaveFileDialog
        {
            Filter = Constants.VideoSaveFilter,
            FileName = Path.GetFileName(suggestedPath),
            InitialDirectory = SafeDirectory(suggestedPath),
            OverwritePrompt = false, // overwrite confirmation is handled by the view model
            AddExtension = true,
            DefaultExt = Constants.OutputExtension,
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <summary>Opens Windows Explorer with the produced file selected.</summary>
    private static void OpenContainingFolder(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"")
                {
                    UseShellExecute = true,
                });
            }
            else
            {
                string? dir = Path.GetDirectoryName(filePath);
                if (dir is not null && Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            }
        }
        catch
        {
            // Opening Explorer is best-effort; ignore failures.
        }
    }

    /// <summary>Returns the directory of <paramref name="path"/> if it exists, otherwise an empty string.</summary>
    private static string SafeDirectory(string path)
    {
        string? dir = Path.GetDirectoryName(path);
        return dir is not null && Directory.Exists(dir) ? dir : string.Empty;
    }
}
