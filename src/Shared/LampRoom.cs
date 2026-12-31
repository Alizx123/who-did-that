using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace WhoDidThat
{
    /// <summary>The dark room with one lamp, drawn the same in the program and in its installer. Always dark, in the light theme too.</summary>
    public class LampRoom : Border
    {
        static Brush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
        static readonly Brush Night = B("#0A1C21"), Metal = B("#2B525A"), Light = B("#FFF0D2"), Mist = B("#9DB5B5"), Shade = B("#06161A");
        readonly UIElement[] beam; readonly UIElement bulb; double now;

        public LampRoom(double light, FrameworkElement who, bool animate)
        {
            var c = new Canvas { Width = 430, Height = 520 };
            var cone = Shape("M190,122 H240 L350,428 H80 Z", new LinearGradientBrush(Stops(.72, 0, .12, 1), 90));
            var pool = At(new Ellipse { Width = 270, Height = 58, Fill = new RadialGradientBrush(Stops(1, 0, .55, .6, .12, 1)) }, 80, 399);
            beam = new UIElement[] { cone, pool }; bulb = At(new Ellipse { Width = 62, Height = 12, Fill = Light }, 184, 117);
            c.Children.Add(cone); c.Children.Add(pool);
            c.Children.Add(Shape("M213,-400 H217 V86 H213 Z", Metal)); c.Children.Add(Shape("M200,84 H230 L236,98 C257,103 270,111 274,123 H156 C160,111 173,103 194,98 Z", Metal));
            c.Children.Add(bulb);
            if (who != null) { c.Children.Add(Shape("M161,428 H269 L295,452 H135 Z", new SolidColorBrush(Color.FromArgb(120, 10, 28, 33)))); c.Children.Add(At(who, 215 - who.Width / 2, 428 - who.Height)); }
            Background = Night; FlowDirection = FlowDirection.LeftToRight; ClipToBounds = true;
            Child = new Viewbox { Child = c, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
            now = animate ? .1 : light; SetLight(light, animate);
        }

        public void SetLight(double to, bool animate)
        {
            foreach (var e in beam) Fade(e, now, to, animate);
            Fade(bulb, .25 + .75 * now, .25 + .75 * to, animate); now = to;
        }
        static void Fade(UIElement e, double from, double to, bool animate)
        {
            e.Opacity = to;
            if (animate && SystemParameters.ClientAreaAnimation) e.BeginAnimation(OpacityProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase() });
            else e.BeginAnimation(OpacityProperty, null);
        }

        /// <summary>The one we don't know yet. The Arabic question mark is drawn, so it looks the same in both languages.</summary>
        public static FrameworkElement Unknown()
        {
            var c = new Canvas { Width = 48, Height = 48 };
            c.Children.Add(new Path { Data = Geometry.Parse("M31,15 A8,8 0 1 0 20,24.4 C22.6,25.4 24,27 24,29.6 V31"), Stroke = Mist, StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            c.Children.Add(At(new Ellipse { Width = 6.8, Height = 6.8, Fill = Mist }, 20.6, 36));
            return new Border { Width = 116, Height = 116, CornerRadius = new CornerRadius(25), Background = Shade, Child = new Viewbox { Child = c, Margin = new Thickness(12) } };
        }

        static GradientStopCollection Stops(params double[] v) { return new GradientStopCollection(Enumerable.Range(0, v.Length / 2).Select(i => new GradientStop(Color.FromArgb((byte)(v[i * 2] * 255), 0xFF, 0xF0, 0xD2), v[i * 2 + 1]))); }
        static Path Shape(string data, Brush fill) { return new Path { Data = Geometry.Parse(data), Fill = fill }; }
        static T At<T>(T e, double x, double y) where T : UIElement { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); return e; }
    }
}
