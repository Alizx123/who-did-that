using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhoDidThat.Core;

namespace WhoDidThat.Ui;

/// <summary>The dark room. How bright the lamp is says how sure we are.</summary>
static class Scene
{
    public const double Off = 0.1;
    public static double Brightness(Confidence c) => c switch { Confidence.Sure => 1, Confidence.Likely => .55, _ => .16 };

    public static FrameworkElement Tile(string app, ImageSource icon, double size, Brush back)
    {
        UIElement inside = icon != null ? new Image { Source = icon, Width = size * .6, Height = size * .6 }
            : new TextBlock { Text = app is { Length: > 0 } ? app[..1].ToUpperInvariant() : "?", FontSize = size * .5, FontWeight = FontWeights.Bold, FontFamily = Look.Plain, Foreground = Look.Light, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (inside is Image im) { RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); }
        return new Border { Width = size, Height = size, CornerRadius = new(size * .21), Background = back, Child = inside };
    }

    public static FrameworkElement Room(double light, FrameworkElement who, bool animate = true) => new LampRoom(light, who, animate);
    public static FrameworkElement Unknown() => LampRoom.Unknown();

    public static FrameworkElement For(Incident i, bool animate = true)
    {
        if (i == null) return Room(Off, null, animate);
        if (i is { Kind: IncidentKind.Steal, Confidence: Confidence.None } || i.App == null && i.Why != "power button")
            return Room(Brightness(Confidence.None), Unknown(), animate);
        if (i.Why == "power button") return Room(1, null, animate);
        return Room(Brightness(i.Confidence), Tile(Words.Name(i), Native.Icon(i.Path), 116, Look.Wax), animate);
    }
}
