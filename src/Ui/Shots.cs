using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WhoDidThat.Core;

namespace WhoDidThat.Ui;

/// <summary>Draws each page to a picture without putting a window on the screen.</summary>
static class Shots
{
    public static void Take(MainWindow w, string folder)
    {
        Directory.CreateDirectory(folder);
        void Shot(string name, double width, double height)
        {
            w.Draw(false); var e = (FrameworkElement)w.Content; w.Content = null;
            var back = new System.Windows.Controls.Border { Child = e, Background = Look.Back, FlowDirection = w.FlowDirection, Width = width, Height = height };
            for (int i = 0; i < 2; i++) { back.Measure(new(width, height)); back.Arrange(new(0, 0, width, height)); back.UpdateLayout(); }
            var bmp = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32); bmp.Render(back);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp)); using var f = File.Create(Path.Combine(folder, name + ".png")); png.Save(f);
            back.Child = null;
        }
        w.Pictures(Shot);
    }
}

partial class MainWindow
{
    public void Pictures(Action<string, double, double> shot)
    {
        foreach (var (lang, theme) in new[] { ("ar", "dark"), ("ar", "light"), ("en", "dark") })
        {
            var t = $"{lang}-{theme}-"; watching = true;
            model.Edit(s => { s.Language = lang; s.Theme = theme; s.Welcomed = false; }); shot(t + "0-welcome", 1180, 780); model.Edit(s => s.Welcomed = true);
            Go(Page.What); shot(t + "1-latest", 1180, 780);
            Go(Page.What, Question.Screen, model.All.FirstOrDefault(i => i is { Kind: IncidentKind.Steal, Confidence: Confidence.None })); shot(t + "2-unsure", 1180, 780);
            Go(Page.What, Question.Black); shot(t + "3-black", 960, 640);
            Go(Page.What, Question.Sleep); devices = Actions.WakeDevices(); shot(t + "4-sleep", 1180, 780);
            Go(Page.Timeline); shot(t + "5-timeline", 1180, 780); Go(Page.Suspects); shot(t + "6-suspects", 1180, 780);
            Go(Page.Changes); shot(t + "7-changes", 1180, 780); Go(Page.Settings); shot(t + "8-settings", 1180, 1000);
        }
    }
}
