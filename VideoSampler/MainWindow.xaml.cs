using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using VideoSampler.ViewModels;

namespace VideoSampler;

/// <summary>
/// Code-behind for the main window. Contains only UI event wiring
/// (drag-and-drop, drop-zone click, log auto-scroll) — all logic lives in
/// <see cref="MainViewModel"/>.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly Brush IdleBorder = (Brush)Application.Current.Resources["BorderBrush"];
    private static readonly Brush HoverBorder = (Brush)Application.Current.Resources["AccentBrush"];

    /// <summary>Initialises the window and hooks the log auto-scroll.</summary>
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is MainViewModel vm)
            vm.LogLines.CollectionChanged += OnLogLinesChanged;
    }

    /// <summary>Keeps the log scrolled to the most recent line.</summary>
    private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        LogScroll.ScrollToEnd();

    // --- Drop zone -------------------------------------------------------

    private void DropZone_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = TryGetVideoPath(e, out _) ? DragDropEffects.Copy : DragDropEffects.None;
        DropZone.BorderBrush = e.Effects == DragDropEffects.Copy ? HoverBorder : IdleBorder;
        e.Handled = true;
    }

    private void DropZone_DragLeave(object sender, DragEventArgs e) =>
        DropZone.BorderBrush = IdleBorder;

    private async void DropZone_Drop(object sender, DragEventArgs e)
    {
        DropZone.BorderBrush = IdleBorder;
        if (ViewModel is not null && TryGetVideoPath(e, out string path))
            await ViewModel.LoadInputAsync(path);
    }

    /// <summary>Clicking the drop zone opens the file browser (same as the browse command).</summary>
    private void DropZone_Click(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel?.BrowseInputCommand.CanExecute(null) == true)
            ViewModel.BrowseInputCommand.Execute(null);
    }

    /// <summary>Extracts the first dropped file path, if the payload is a single file.</summary>
    private static bool TryGetVideoPath(DragEventArgs e, out string path)
    {
        path = string.Empty;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            return false;

        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files &&
            File.Exists(files[0]))
        {
            path = files[0];
            return true;
        }

        return false;
    }
}
