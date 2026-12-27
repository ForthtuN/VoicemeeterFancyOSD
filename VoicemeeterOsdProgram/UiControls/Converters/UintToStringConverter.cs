using System;
using System.Globalization;
using System.Windows.Data;

namespace VoicemeeterOsdProgram.UiControls.Converters;

internal class UintToStringConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if ((value is uint v) && (targetType == typeof(string)))
        {
            return System.Convert.ToString(v, culture);
        }
        else
        {
            throw new InvalidOperationException();
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (targetType != typeof(uint)) throw new InvalidOperationException($"Unsupported type {targetType}");

        if (value is not string str) throw new InvalidOperationException("Value is not a string");

        if (uint.TryParse(str, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, culture, out uint number))
        {
            return number;
        }
        else
        {
            return Binding.DoNothing;
        }
    }

}
