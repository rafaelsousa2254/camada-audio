using System.Globalization;
using System.Windows.Data;

namespace CamadaAudio.UI.Converters;

/// <summary>Converte um nível 0..100 em escala 0..1 (usado no ScaleTransform dos medidores).</summary>
public sealed class PercentToScaleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var percent = value is double d ? d : 0;
        if (percent < 0) percent = 0;
        if (percent > 100) percent = 100;
        return percent / 100d;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
