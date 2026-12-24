using System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Data;

namespace Kvarta.Common
{
    /// <summary>Visible for true and for any non-empty value. The parameter "not" turns it around.</summary>
    public sealed class VisibleConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            var text = value as string;
            var on = value is bool ? (bool)value : text != null ? text.Length > 0 : value != null;
            if (Equals(parameter, "not")) on = !on;
            return on ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>Dims what cannot be used.</summary>
    public sealed class DimConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            return value is bool && (bool)value ? 1.0 : 0.35;
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotSupportedException();
        }
    }
}
