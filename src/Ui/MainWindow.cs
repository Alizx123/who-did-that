using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using WhoDidThat.Core;
using static WhoDidThat.Ui.Look;
using Path = System.Windows.Shapes.Path;

namespace WhoDidThat.Ui;

enum Page { What, Timeline, Suspects, Changes, Settings }
enum Question { Latest, Screen, Black, Sleep }

/// <summary>The window: title bar, menu, one page, and a line at the bottom that says what a button did.</summary>
partial class MainWindow : Window
{
    readonly Model model;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly DispatcherTimer hide = new() { Interval = TimeSpan.FromSeconds(12) };
    readonly Border said = new() { Visibility = Visibility.Collapsed };
    Page page; Question question; Incident chosen; bool watching;

    public MainWindow(Model model)
    {
        this.model = model;
        Width = 1180; Height = 780; MinWidth = 960; MinHeight = 640; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/WhoDidThat;component/app.ico"));
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 36, ResizeBorderThickness = new(6), GlassFrameThickness = new(0, 0, 0, 1), UseAeroCaptionButtons = false });
        AutomationProperties.SetLiveSetting(said, AutomationLiveSetting.Polite);
        StateChanged += (_, _) => Draw();
        timer.Tick += (_, _) => { bool now = model.Watching; if (model.Refresh() | now != watching) { watching = now; if (page is Page.What or Page.Timeline or Page.Suspects && !Busy) Draw(false); } };
        hide.Tick += (_, _) => { said.Visibility = Visibility.Collapsed; hide.Stop(); };
        model.Refresh(true); watching = model.Watching; timer.Start();
        Draw();
        Loaded += async (_, _) => { var s = model.Settings; if (s.Welcomed && s.CheckUpdates && model.Place.Arguments.Length == 0 && !(DateTime.UtcNow - s.LastCheck < TimeSpan.FromDays(1))) await LookForUpdate(false); };
    }

    /// <summary>Not redrawn under somebody's hands.</summary>
    bool Busy => Keyboard.FocusedElement is TextBox || Mouse.LeftButton == MouseButtonState.Pressed || working;
    bool working;

    /// <summary>The lamp or the shortcut was used while the window was already there: show the newest thing.</summary>
    public void ComeBack()
    {
        model.Refresh(true); page = Page.What; question = Question.Latest; chosen = null; Draw();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show(); Activate();
    }

    public void Go(Page p, Question q = Question.Latest, Incident i = null) { page = p; question = q; chosen = i; blockers = null; devices = null; Draw(); }

    public void Draw(bool animate = true)
    {
        Use(model.Settings);
        Title = T("مين عمل كده؟", "Who Did That?");
        FlowDirection = Arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Background = Back;
        var all = new DockPanel { Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0) };
        var bar = TitleBar(); DockPanel.SetDock(bar, Dock.Top); all.Children.Add(bar);
        if (!model.Settings.Welcomed) all.Children.Add(Welcome(animate));
        else
        {
            var menu = Menu(); DockPanel.SetDock(menu, Dock.Left); all.Children.Add(menu);
            if (!watching) { var w = NotWatching(); DockPanel.SetDock(w, Dock.Top); all.Children.Add(w); }
            if (update != null) { var u = NewVersion(); DockPanel.SetDock(u, Dock.Top); all.Children.Add(u); }
            (said.Parent as Panel)?.Children.Remove(said); DockPanel.SetDock(said, Dock.Bottom); all.Children.Add(said);
            all.Children.Add(page switch { Page.Timeline => Timeline(), Page.Suspects => Suspects(), Page.Changes => Changes(), Page.Settings => SettingsPage(), _ => What(animate) });
        }
        Content = all;
    }

    /// <summary>One line at the bottom, with a way back when there is one.</summary>
    public void Say(string text, string back = null, Action undo = null)
    {
        var row = new DockPanel();
        if (undo != null) { var b = Button(back, () => { said.Visibility = Visibility.Collapsed; undo(); }).At(16); b.Background = Light; ((TextBlock)b.Content).Foreground = Night; DockPanel.SetDock(b, Dock.Right); row.Children.Add(b); }
        var t = Text(text, 15, Light); t.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(t);
        said.Child = row; said.Background = Lamp; said.Padding = new(24, 10, 24, 10); said.Visibility = Visibility.Visible;
        hide.Stop(); hide.Start();
    }

    FrameworkElement TitleBar()
    {
        var bar = new DockPanel { Height = 36, Background = Back };
        void Glyph(string data, string name, Action click)
        {
            var b = new Button { Width = 46, Background = Brushes.Transparent, Tag = new CornerRadius(0), Content = new Path { Data = Geometry.Parse(data), Stroke = Dim, StrokeThickness = 1, Width = 11, Height = 11 } };
            AutomationProperties.SetName(b, name); WindowChrome.SetIsHitTestVisibleInChrome(b, true); b.Click += (_, _) => click(); b.IsTabStop = false;
            DockPanel.SetDock(b, Dock.Right); bar.Children.Add(b);
        }
        Glyph("M0.5,0.5 L10.5,10.5 M10.5,0.5 L0.5,10.5", T("قفل", "Close"), Close);
        Glyph("M0.5,0.5 H10.5 V10.5 H0.5 Z", T("تكبير", "Maximize"), () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        Glyph("M0.5,5.5 H10.5", T("تصغير", "Minimize"), () => WindowState = WindowState.Minimized);
        bar.Children.Add(new Border());
        return bar;
    }

    FrameworkElement Menu()
    {
        var logo = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(8, 2, 8, 20) };
        logo.Children.Add(new Image { Source = Logo, Width = 34, Height = 34 });
        var name = Title(T("مين عمل كده؟", "Who Did That?"), Arabic ? 24 : 18).At(10); name.VerticalAlignment = VerticalAlignment.Center; logo.Children.Add(name);
        var p = Stack(logo);
        void Item(Page to, string text, string icon)
        {
            bool on = page == to; var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Path { Data = Geometry.Parse(icon), Stroke = on ? Ink : Dim, StrokeThickness = 1.7, Width = 20, Height = 20, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            row.Children.Add(Text(text, 15, on ? Ink : Dim, on).At(12));
            var b = new Button { Content = row, Background = on ? Soft : Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new(12, 9, 12, 9), Margin = new(0, 0, 0, 4) };
            AutomationProperties.SetName(b, text); AutomationProperties.SetItemStatus(b, on ? T("الصفحة الحالية", "current page") : "");
            b.Click += (_, _) => { only = null; Go(to); }; p.Children.Add(b);
        }
        Item(Page.What, T("إيه اللي حصل", "What happened"), "M10,2 V5 M5,10 A5,5 0 0 1 15,10 Z M6,13 L4,18 M14,13 L16,18 M10,13 V18");
        Item(Page.Timeline, T("الخط الزمني", "Timeline"), "M2,10 H18 M5,7 V13 M11,5 V15 M15,8 V12");
        Item(Page.Suspects, T("المتهمين", "Suspects"), "M4,17 V9 H7 V17 M9,17 V4 H12 V17 M14,17 V11 H17 V17");
        Item(Page.Changes, T("اللي غيّرته", "Your changes"), "M4,8 H13 A4,4 0 0 1 13,16 H8 M7,5 L4,8 L7,11");
        Item(Page.Settings, T("الإعدادات", "Settings"), "M3,6 H17 M3,14 H17 M7,4 V8 M13,12 V16");
        return new Border { Child = p, Width = 218, Padding = new(12, 6, 12, 12), BorderBrush = Edge, BorderThickness = new(0, 0, 1, 0) };
    }

    static BitmapSource Logo => logo ??= BitmapDecoder.Create(new Uri("pack://application:,,,/WhoDidThat;component/app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First(f => f.PixelWidth <= 64);
    static BitmapSource logo;

    FrameworkElement NotWatching()
    {
        var row = new DockPanel(); var b = Button(T("شغّل المراقبة", "Start watching"), StartWatching, true).At(16); DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
        var t = Text(T("المراقبة واقفة، فمفيش حاجة جديدة هتتسجل.", "Nobody is watching, so nothing new will be recorded."), 15, null, true); t.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(t);
        return new Border { Child = row, Background = Soft, Padding = new(24, 10, 24, 10) };
    }

    async void StartWatching()
    {
        try { model.StartWatching(); } catch (System.ComponentModel.Win32Exception) { Say(T("ملف المراقب مش موجود جنب البرنامج.", "The recorder's file is not next to this program.")); return; }
        for (int i = 0; i < 25 && !model.Watching; i++) await Task.Delay(200);
        watching = model.Watching; model.Refresh(true); Draw();
    }

    // ---- first start

    FrameworkElement Welcome(bool animate)
    {
        var g = Halves(Scene.Room(.3, Scene.Unknown(), animate));
        bool start = true;
        var box = Check(T("يبدأ مع الويندوز", "Start with Windows"), T("عشان يشوف الحادثة وقت ما تحصل", "So it sees things when they happen"), start, v => start = v);
        var say = Stack(
            Title(T("مين عمل كده؟", "Who Did That?"), 54),
            Text(T("لما حاجة غريبة تحصل على جهازك، البرنامج ده يقولك مين عملها.", "When something odd happens on your PC, this tells you who did it."), 18).At(0, 6, 0, 22),
            Fact(T("مين خطف الشاشة؟", "Who took the screen?"), T("لما تخرج من لعبة لوحدك", "When you are thrown out of a game")),
            Fact(T("إيه الشباك الأسود؟", "What was that black window?"), T("اللي بيظهر ويختفي", "The one that comes and goes")),
            Fact(T("مين صحّى الجهاز؟", "Who woke the PC?"), T("أو مانعه ينام", "Or keeps it awake")),
            Text(T("مش بنسجل اللي بتكتبه ولا عناوين الشبابيك، وكل حاجة بتفضل على جهازك.", "What you type and window titles are never recorded, and everything stays on this PC."), 15, Dim).At(0, 18, 0, 14),
            Startup.Installed ? null : box, // the installer has already asked
            Buttons(Button(T("ابدأ المراقبة", "Start watching"), () =>
            {
                try { if (start && !Startup.Installed && model.Place.Arguments.Length == 0) Startup.SetRunKey(true); } catch (UnauthorizedAccessException) { }
                model.Edit(s => s.Welcomed = true); StartWatching();
            }, true), Button(Arabic ? "English" : "العربية", () => { model.Edit(s => s.Language = Arabic ? "en" : "ar"); Draw(false); })).At(0, 22));
        g.Children.Add(Scroll(say.At(48, 26, 40, 24)));
        return g;
    }

    static WrapPanel Buttons(params Button[] all) { var p = new WrapPanel(); foreach (var b in all) if (b != null) p.Children.Add(b); return p; }

    /// <summary>Words on one side, the dark room on the other.</summary>
    static Grid Halves(FrameworkElement room)
    {
        var g = new Grid(); g.ColumnDefinitions.Add(new() { Width = new(1.45, GridUnitType.Star) }); g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        Grid.SetColumn(room, 1); g.Children.Add(room); return g;
    }

    static FrameworkElement Check(string text, string more, bool on, Action<bool> set)
    {
        var mark = new Border { Width = 22, Height = 22, CornerRadius = new(5), BorderThickness = new(2), FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 2, 12, 0) };
        var words = Stack(Text(text, 15, null, true), Text(more, 14, Dim)); var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, words } };
        var b = new System.Windows.Controls.Primitives.ToggleButton { IsChecked = on, Content = row, Cursor = Cursors.Hand, FocusVisualStyle = (Style)Application.Current.FindResource("Focus"), HorizontalAlignment = HorizontalAlignment.Left, Template = Plain(), Margin = new(0, 0, 0, 12) };
        AutomationProperties.SetName(b, text); AutomationProperties.SetHelpText(b, more);
        void Paint() { bool v = b.IsChecked == true; mark.Background = v ? Ink : Brushes.Transparent; mark.BorderBrush = v ? Ink : Dim; mark.Child = v ? new Path { Data = Geometry.Parse("M4,9 L8,13 L15,4"), Stroke = OnInk, StrokeThickness = 2.4 } : null; }
        b.Click += (_, _) => { set(b.IsChecked == true); Paint(); }; Paint();
        return b;
        static ControlTemplate Plain() { var f = new FrameworkElementFactory(typeof(ContentPresenter)); var d = new FrameworkElementFactory(typeof(Border)); d.SetValue(Border.BackgroundProperty, Brushes.Transparent); d.AppendChild(f); return new(typeof(System.Windows.Controls.Primitives.ToggleButton)) { VisualTree = d }; }
    }
}
