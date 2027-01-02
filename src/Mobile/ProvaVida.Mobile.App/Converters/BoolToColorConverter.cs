using System.Globalization;

namespace ProvaVida.Mobile.App.Converters;

/// <summary>
/// Converte bool para cor do botão de check-in:
/// true (feito hoje) → verde (SeaGreen) | false → roxo primário
/// </summary>
public class BoolToColorConverter : IValueConverter
{
    private static readonly Color PrimaryColor = Color.FromArgb("#774CCC");

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool feito && feito)
            return Colors.SeaGreen;

        if (Microsoft.Maui.Controls.Application.Current?.Resources.TryGetValue("Primary", out var primaryResource) == true &&
            primaryResource is Color color)
        {
            return color;
        }

        return PrimaryColor;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
