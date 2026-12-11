using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace UniversalBackupTool.UI.Helpers
{
    /// <summary>
    /// true → Collapsed, false → Visible.
    /// </summary>
    public class InverseBooleanToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is true)
                return Visibility.Collapsed;

            return Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not Visibility.Visible;
    }
}