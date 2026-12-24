using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CamadaAudio.UI.Views;

public partial class BusMasterCard : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(BusMasterCard), new PropertyMetadata(""));
    public static readonly DependencyProperty SubtitleProperty =
        DependencyProperty.Register(nameof(Subtitle), typeof(string), typeof(BusMasterCard), new PropertyMetadata(""));
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(string), typeof(BusMasterCard), new PropertyMetadata(""));
    public static readonly DependencyProperty PanelBackgroundProperty =
        DependencyProperty.Register(nameof(PanelBackground), typeof(Brush), typeof(BusMasterCard));
    public static readonly DependencyProperty PanelBorderProperty =
        DependencyProperty.Register(nameof(PanelBorder), typeof(Brush), typeof(BusMasterCard));
    public static readonly DependencyProperty AccentProperty =
        DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(BusMasterCard));
    public static readonly DependencyProperty MeterBackgroundProperty =
        DependencyProperty.Register(nameof(MeterBackground), typeof(Brush), typeof(BusMasterCard));
    public static readonly DependencyProperty VolumeProperty =
        DependencyProperty.Register(nameof(Volume), typeof(double), typeof(BusMasterCard),
            new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(double), typeof(BusMasterCard), new PropertyMetadata(0d));
    public static readonly DependencyProperty OutputsProperty =
        DependencyProperty.Register(nameof(Outputs), typeof(IEnumerable), typeof(BusMasterCard));
    public static readonly DependencyProperty SelectedOutputProperty =
        DependencyProperty.Register(nameof(SelectedOutput), typeof(object), typeof(BusMasterCard),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty DevicesEnabledProperty =
        DependencyProperty.Register(nameof(DevicesEnabled), typeof(bool), typeof(BusMasterCard), new PropertyMetadata(true));
    public static readonly DependencyProperty MutedProperty =
        DependencyProperty.Register(nameof(Muted), typeof(bool), typeof(BusMasterCard),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty RoutedProperty =
        DependencyProperty.Register(nameof(Routed), typeof(bool), typeof(BusMasterCard),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty RouteEnabledProperty =
        DependencyProperty.Register(nameof(RouteEnabled), typeof(bool), typeof(BusMasterCard), new PropertyMetadata(true));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Subtitle { get => (string)GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }
    public string Icon { get => (string)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public Brush PanelBackground { get => (Brush)GetValue(PanelBackgroundProperty); set => SetValue(PanelBackgroundProperty, value); }
    public Brush PanelBorder { get => (Brush)GetValue(PanelBorderProperty); set => SetValue(PanelBorderProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Brush MeterBackground { get => (Brush)GetValue(MeterBackgroundProperty); set => SetValue(MeterBackgroundProperty, value); }
    public double Volume { get => (double)GetValue(VolumeProperty); set => SetValue(VolumeProperty, value); }
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public IEnumerable Outputs { get => (IEnumerable)GetValue(OutputsProperty); set => SetValue(OutputsProperty, value); }
    public object? SelectedOutput { get => GetValue(SelectedOutputProperty); set => SetValue(SelectedOutputProperty, value); }
    public bool DevicesEnabled { get => (bool)GetValue(DevicesEnabledProperty); set => SetValue(DevicesEnabledProperty, value); }
    public bool Muted { get => (bool)GetValue(MutedProperty); set => SetValue(MutedProperty, value); }
    public bool Routed { get => (bool)GetValue(RoutedProperty); set => SetValue(RoutedProperty, value); }
    public bool RouteEnabled { get => (bool)GetValue(RouteEnabledProperty); set => SetValue(RouteEnabledProperty, value); }

    public BusMasterCard() => InitializeComponent();
}
