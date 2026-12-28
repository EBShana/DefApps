using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace DefApps.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool flag = value is bool b && b;
        if (Invert) flag = !flag;
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool hasValue = value is not null && (value is not string s || !string.IsNullOrEmpty(s));
        if (Invert) hasValue = !hasValue;
        return hasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class InvertBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b ? !b : true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b ? !b : false;
}

public sealed class LockStateToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush LockedBg = CreateFrozen(Color.FromArgb(0x22, 0x10, 0x7C, 0x41));
    private static readonly SolidColorBrush LockedFg = CreateFrozen(Color.FromRgb(0x0E, 0x7A, 0x0D));
    private static readonly SolidColorBrush UnlockedBg = CreateFrozen(Color.FromArgb(0x16, 0x80, 0x80, 0x80));
    private static readonly SolidColorBrush UnlockedFg = CreateFrozen(Color.FromRgb(0x75, 0x75, 0x75));

    public bool IsForeground { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool isLocked = value is bool b && b;
        if (IsForeground)
            return isLocked ? LockedFg : UnlockedFg;
        return isLocked ? LockedBg : UnlockedBg;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();

    private static SolidColorBrush CreateFrozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
