using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CamadaAudio.UI.Views;

/// <summary>Faixa de canal do console: cabeçalho colorido, corpo com os controles reais e rodapé de estado.</summary>
public partial class ChannelStrip : UserControl
{
    public static readonly DependencyProperty NumberProperty =
        DependencyProperty.Register(nameof(Number), typeof(string), typeof(ChannelStrip), new PropertyMetadata(""));
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(ChannelStrip), new PropertyMetadata(""));
    public static readonly DependencyProperty AccentProperty =
        DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(ChannelStrip));
    public static readonly DependencyProperty AccentDimProperty =
        DependencyProperty.Register(nameof(AccentDim), typeof(Brush), typeof(ChannelStrip));
    public static readonly DependencyProperty BadgeProperty =
        DependencyProperty.Register(nameof(Badge), typeof(string), typeof(ChannelStrip), new PropertyMetadata(""));
    public static readonly DependencyProperty BadgeBackgroundProperty =
        DependencyProperty.Register(nameof(BadgeBackground), typeof(Brush), typeof(ChannelStrip));
    public static readonly DependencyProperty BadgeForegroundProperty =
        DependencyProperty.Register(nameof(BadgeForeground), typeof(Brush), typeof(ChannelStrip));
    public static readonly DependencyProperty FooterProperty =
        DependencyProperty.Register(nameof(Footer), typeof(string), typeof(ChannelStrip), new PropertyMetadata(""));
    public static readonly DependencyProperty BodyProperty =
        DependencyProperty.Register(nameof(Body), typeof(object), typeof(ChannelStrip));

    public string Number { get => (string)GetValue(NumberProperty); set => SetValue(NumberProperty, value); }
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Brush AccentDim { get => (Brush)GetValue(AccentDimProperty); set => SetValue(AccentDimProperty, value); }
    public string Badge { get => (string)GetValue(BadgeProperty); set => SetValue(BadgeProperty, value); }
    public Brush BadgeBackground { get => (Brush)GetValue(BadgeBackgroundProperty); set => SetValue(BadgeBackgroundProperty, value); }
    public Brush BadgeForeground { get => (Brush)GetValue(BadgeForegroundProperty); set => SetValue(BadgeForegroundProperty, value); }
    public string Footer { get => (string)GetValue(FooterProperty); set => SetValue(FooterProperty, value); }

    /// <summary>Conteúdo do corpo da faixa (controles do canal).</summary>
    public object? Body { get => GetValue(BodyProperty); set => SetValue(BodyProperty, value); }

    public ChannelStrip() => InitializeComponent();
}
