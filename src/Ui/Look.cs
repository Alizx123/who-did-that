using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using WhoDidThat.Core;

namespace WhoDidThat.Ui;

/// <summary>The identity: five colours, two fonts. Red is only for the accused.</summary>
static class Look
{
    public static bool Arabic, Dark;
    static SolidColorBrush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
    public static readonly Brush Night = B("#0A1C21"), Wall = B("#1F434B"), Lamp = B("#2B525A"), Mist = B("#9DB5B5"), Light = B("#FFF0D2"), Wax = B("#CF4633"), Shade = B("#06161A");
    static readonly Brush day = B("#EEF2EF"), dayLine = B("#C3CECA"), dayButton = B("#D3DDD9"), dayInk = B("#12262A"), dayDim = B("#4A6166");
    public static Brush Back => Dark ? Night : day;
    public static Brush Edge => Dark ? Wall : dayLine;
    public static Brush Soft => Dark ? Wall : dayButton;
    public static Brush Ink => Dark ? Light : dayInk;
    public static Brush Dim => Dark ? Mist : dayDim;
    public static Brush OnInk => Dark ? Night : Light;

    public static readonly FontFamily Hand = new(new Uri("pack://application:,,,/WhoDidThat;component/"), "./Fonts/#Aref Ruqaa, Segoe UI");
    public static readonly FontFamily Plain = new(new Uri("pack://application:,,,/WhoDidThat;component/"), "./Fonts/#IBM Plex Sans Arabic, Segoe UI");

    public static void Use(UserSettings s)
    {
        Arabic = (s.Language is "ar" or "en" ? s.Language : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) == "ar";
        Dark = s.Theme switch { "dark" => true, "light" => false, _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0 };
    }

    public static string T(string ar, string en) => Arabic ? ar : en;

    public static TextBlock Text(string s, double size = 15, Brush color = null, bool bold = false) => new()
    {
        Text = s, FontSize = size, Foreground = color ?? Ink, FontFamily = Plain, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap,
    };

    /// <summary>A name from Windows, such as "HID mouse (001)": always left to right inside, so its brackets stay right.</summary>
    public static TextBlock Latin(string s) { var t = Text(s); t.FlowDirection = FlowDirection.LeftToRight; t.TextAlignment = Arabic ? TextAlignment.Right : TextAlignment.Left; t.VerticalAlignment = VerticalAlignment.Center; return t; }

    public static TextBlock Title(string s, double size = 40) { var t = Text(s, size, null, true); t.FontFamily = Hand; t.FontWeight = FontWeights.Bold; AutomationProperties.SetHeadingLevel(t, AutomationHeadingLevel.Level1); return t; }

    public static Button Button(string s, Action click, bool main = false)
    {
        var b = new Button { Content = new TextBlock { Text = s, FontFamily = Plain, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = main ? OnInk : Ink }, Background = main ? Ink : Soft, Padding = new(18, 8, 18, 9), Margin = new(0, 0, 8, 8) };
        AutomationProperties.SetName(b, s); b.Click += (_, _) => click();
        return b;
    }

    public static Button Link(string s, Action click)
    {
        var b = Button(s, click); b.Background = Brushes.Transparent; b.Padding = new(0, 4, 0, 4); b.HorizontalAlignment = HorizontalAlignment.Left;
        var t = (TextBlock)b.Content; t.Foreground = Dim; t.FontWeight = FontWeights.Normal; t.TextDecorations = TextDecorations.Underline;
        return b;
    }

    /// <summary>A row of choices where one is on.</summary>
    public static Panel Choices<V>(string name, V now, Action<V> pick, params (V Value, string Text)[] all)
    {
        var p = new WrapPanel(); AutomationProperties.SetName(p, name);
        foreach (var (v, text) in all)
        {
            bool on = EqualityComparer<V>.Default.Equals(v, now);
            var b = Button(text, () => pick(v), on); AutomationProperties.SetItemStatus(b, on ? T("مختار", "selected") : "");
            p.Children.Add(b);
        }
        return p;
    }

    public static T1 At<T1>(this T1 e, double left = 0, double top = 0, double right = 0, double bottom = 0) where T1 : FrameworkElement { e.Margin = new(left, top, right, bottom); return e; }
    public static StackPanel Stack(params UIElement[] all) { var p = new StackPanel(); foreach (var e in all) if (e != null) p.Children.Add(e); return p; }
    public static ScrollViewer Scroll(UIElement e) => new() { Content = e, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };

    /// <summary>Label on one side, value on the other, a thin line under them.</summary>
    public static FrameworkElement Fact(string label, string value, string tip = null)
    {
        var g = new DockPanel(); var l = Text(label, 15, Dim); DockPanel.SetDock(l, Dock.Left); g.Children.Add(l);
        var v = Text(value, 15).At(24); v.TextAlignment = TextAlignment.Right; v.ToolTip = tip; g.Children.Add(v);
        return new Border { Child = g, BorderBrush = Edge, BorderThickness = new(0, 0, 0, 1), Padding = new(0, 8, 0, 8) };
    }
}
