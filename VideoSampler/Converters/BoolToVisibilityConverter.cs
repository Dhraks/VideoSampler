using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace VideoSampler.Converters;

/// <summary>
/// Converts a <see cref="bool"/> to <see cref="Visibility"/>. Set
/// <see cref="Invert"/> to true to map false→Visible / true→Collapsed.
/// </summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    /// <summary>When true, the boolean meaning is inverted.</summary>
    public bool Invert { get; set; }

    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool flag = value is bool b && b;
        if (Invert)
            flag = !flag;
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
