using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WhoDidThat.Core;
using static WhoDidThat.Ui.Look;

namespace WhoDidThat.Ui;

partial class MainWindow
{
    List<Blocker> blockers; List<string> devices; string only; int kind, shown = 100;

    // ---- what happened

    FrameworkElement What(bool animate)
    {
        var i = chosen ?? model.All.FirstOrDefault(x => question switch
        {
            Question.Screen => x.Kind == IncidentKind.Steal, Question.Black => x.Kind == IncidentKind.Flash, Question.Sleep => x.Kind is IncidentKind.Wake or IncidentKind.Blocker,
            _ => Model.Accuses(x) || x.Kind == IncidentKind.Steal,
        });
        var top = Choices(T("السؤال", "Question"), chosen == null ? question : (Question)(-1), q => Go(Page.What, q),
            (Question.Latest, T("آخر حاجة", "Latest")), (Question.Screen, T("مين خطف الشاشة؟", "Who took the screen?")), (Question.Black, T("إيه الشباك الأسود؟", "What was that black window?")), (Question.Sleep, T("مين صحّاه أو مانعه ينام؟", "Who woke it or keeps it awake?"))).At(36, 4, 24, 0);
        var g = Halves(Scene.For(i, animate));
        g.Children.Add(Scroll((i == null ? Quiet() : Tell(i)).At(36, 14, 32, 16)));
        var day = Today(); var all = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(day, Dock.Bottom); all.Children.Add(top); all.Children.Add(day); all.Children.Add(g);
        return all;
    }

    StackPanel Quiet() => Stack(
        Title(T("الدنيا هادية", "All quiet"), 46),
        Text(question switch
        {
            Question.Screen => T("محدش خطف الشاشة منك لحد دلوقتي.", "Nobody has taken the screen from you so far."),
            Question.Black => T("مفيش شباك أسود ظهر واختفى لحد دلوقتي.", "No black window has come and gone so far."),
            Question.Sleep => T("مفيش سجل إن الجهاز نام وصحي قريب.", "There is no record of the PC sleeping and waking lately."),
            _ => T("مفيش حوادث اتسجلت. لو حصلت حاجة، اللمبة اللي جنب الساعة هتنوّر.", "Nothing has been recorded. If something happens, the lamp next to the clock lights up."),
        }, 17).At(0, 4, 0, 16),
        question == Question.Latest ? Text(T("لو حصلت حاجة وانت مركّز، دوس Ctrl+Alt+W في أي وقت.", "If something happens while you are busy, press Ctrl+Alt+W at any time."), 15, Dim) : null,
        question == Question.Sleep ? AwakePart() : null);

    StackPanel Tell(Incident i)
    {
        var p = Stack(Text(Words.When(i.Time), 15, Dim), Title(Words.Title(i), 42).At(0, 6, 0, 6), Text(Words.Story(i), 16).At(0, 0, 0, 14));
        var facts = Stack(Fact(T("درجة التأكد", "How sure?"), Words.Sure(i.Confidence)), Fact(T("عرفنا منين؟", "How do we know?"), Words.Proof(i)));
        if (i.Victim != null && i.Kind == IncidentKind.Steal) facts.Children.Add(Fact(T("كان قدامك", "You were in"), i.Victim + (i.Fullscreen ? T("، مالي الشاشة", ", full screen") : "")));
        if (i.Kind is IncidentKind.Steal or IncidentKind.Flash) facts.Children.Add(Fact(T("مين شغّله؟", "Who started it?"), i.Task != null ? T("غالباً مهمة مجدولة: ", "Probably a scheduled task: ") + System.IO.Path.GetFileName(i.Task) : Words.Starter(i.StartedBy), i.Task));
        if (i.Script != null) facts.Children.Add(Fact(T("كان بيشغّل", "It was running"), System.IO.Path.GetFileName(i.Script), i.Script));
        if (i.Lasted is { } s && i.Kind == IncidentKind.Flash) facts.Children.Add(Fact(T("قعد", "It lasted"), Words.Lasted(s)));
        if (Model.Accuses(i) && model.Before(i) is > 0 and var n) facts.Children.Add(Fact(T("عملها قبل كده", "Did it before"), Words.Times(n) + T(" في 7 أيام", " in 7 days")));
        p.Children.Add(facts);

        bool guilty = Model.Accuses(i); var row = new WrapPanel { Margin = new(0, 18, 0, 0) };
        if (guilty && Actions.CanStop(i.Task)) row.Children.Add(Button(T("وقّف المهمة", "Stop the task"), () => StopTask(i.Task), true));
        if (guilty && Actions.CanClose(i.Path) && Native.Running(i.Path).Count > 0) row.Children.Add(Button(T("اقفله", "Close it"), () => CloseApp(i.Path, Words.Name(i)), row.Children.Count == 0));
        if (i.Path != null && System.IO.File.Exists(i.Path)) row.Children.Add(Button(T("افتح مكانه", "Show the file"), () => { if (Actions.ShowFile(i.Path) != Outcome.Done) Say(Words.Problem(Outcome.NotFound)); }));
        if (guilty && i.App != null && i.Kind != IncidentKind.Wake) row.Children.Add(Button(T("تجاهله", "Ignore it"), () => Ignore(i.App, Words.Name(i))));
        if (row.Children.Count > 0) p.Children.Add(row);
        if (guilty && i.Task != null && !Actions.CanStop(i.Task)) p.Children.Add(Text(T("دي مهمة من الويندوز نفسه، فمش بنوقفها عشان الجهاز يفضل سليم.", "This task belongs to Windows, so we leave it alone to keep the PC healthy."), 14, Dim).At(0, 6));
        else if (guilty && i.Kind != IncidentKind.Wake && i.Path != null && Actions.PartOfWindows(i.Path)) p.Children.Add(Text(T("ده برنامج من الويندوز نفسه، فمش بنقفله. المهم مين شغّله.", "This program is part of Windows, so we don't close it. What matters is who started it."), 14, Dim).At(0, 6));
        if (guilty && i.Kind != IncidentKind.Wake) p.Children.Add(Link(T("الحكم ده غلط؟ قولّنا وهنشيله", "Is this verdict wrong? Remove it"), () => Wrong(i)));
        if (i.Kind is IncidentKind.Wake or IncidentKind.Blocker) p.Children.Add(AwakePart());
        return p;
    }

    /// <summary>The two questions about sleep that are asked on the spot.</summary>
    FrameworkElement AwakePart()
    {
        var p = new StackPanel { Margin = new(0, 18, 0, 0) };
        p.Children.Add(Buttons(Button(T("مين مانعه ينام دلوقتي؟", "Who keeps it awake now?"), AskBlockers, true), Button(T("مين يقدر يصحّيه؟", "What can wake it?"), () => { devices = Actions.WakeDevices(); blockers = null; Draw(false); })));
        if (blockers == null && devices == null) p.Children.Add(Text(T("السؤال الأول محتاج موافقتك على صلاحية الـ Admin من الويندوز.", "The first question needs your OK for admin rights from Windows."), 14, Dim));
        if (blockers != null)
        {
            if (blockers.Count == 0) p.Children.Add(Text(T("مفيش حد مانعه ينام دلوقتي.", "Nothing keeps it awake right now."), 16, null, true));
            foreach (var b in blockers.GroupBy(b => b.Name)) p.Children.Add(Fact(b.First().Kind == "PROCESS" ? System.IO.Path.GetFileNameWithoutExtension(b.Key) : b.Key, b.All(x => x.Section == "DISPLAY") ? T("مانع الشاشة تطفي", "keeps the screen on") : T("مانع الجهاز ينام", "keeps the PC awake"), b.Key));
        }
        if (devices != null)
        {
            if (devices.Count == 0) p.Children.Add(Text(T("مفيش جهاز مسموح له يصحّي الكمبيوتر.", "No device is allowed to wake the PC."), 16, null, true));
            foreach (var d in devices)
            {
                var r = new DockPanel(); var b = Button(T("امنعه", "Don't let it"), () => StopWake(d)); AutomationProperties.SetName(b, T("امنع ", "Don't let it: ") + d); DockPanel.SetDock(b, Dock.Right); r.Children.Add(b);
                r.Children.Add(Latin(d));
                p.Children.Add(new Border { Child = r, BorderBrush = Edge, BorderThickness = new(0, 0, 0, 1), Padding = new(0, 8, 0, 0) });
            }
            if (devices.Count > 0) p.Children.Add(Text(T("لو منعت الكيبورد والماوس، صحّي الجهاز بزرار الباور.", "If you stop the keyboard and mouse, wake the PC with its power button."), 14, Dim).At(0, 8));
        }
        return p;
    }

    FrameworkElement Today()
    {
        var today = model.All.Where(i => i.Time.ToLocalTime().Date == DateTime.Today && i.Kind != IncidentKind.Blocker).ToList(); int bad = today.Count(Model.Accuses);
        var head = new DockPanel(); var n = Text(bad == 0 ? T("مفيش حوادث", "Nothing happened") : Arabic ? bad switch { 1 => "حادثة واحدة", 2 => "حادثتين", <= 10 => $"{bad} حوادث", _ => $"{bad} حادثة" } : bad == 1 ? "1 incident" : $"{bad} incidents", 14, Dim);
        DockPanel.SetDock(n, Dock.Right); head.Children.Add(n); head.Children.Add(Text(T("النهارده", "Today"), 15, null, true));
        var c = new Canvas { Height = 48 };
        void Lay()
        {
            c.Children.Clear(); double w = c.ActualWidth - 40; if (w < 100) return;
            double X(DateTime t) => 20 + w * t.TimeOfDay.TotalHours / 24;
            c.Children.Add(new Rectangle { Width = w, Height = 2, Fill = Edge, RenderTransform = new TranslateTransform(20, 13) });
            foreach (var h in new[] { 0, 6, 12, 18, 24 }) { var t = Text((h % 12 == 0 ? 12 : h % 12) + " " + (h is 0 or 6 or 24 ? T("ص", "AM") : T("م", "PM")), 13, Dim); t.Width = 50; t.TextAlignment = TextAlignment.Center; Canvas.SetLeft(t, w * h / 24 - 5); Canvas.SetTop(t, 26); c.Children.Add(t); }
            foreach (var i in today.AsEnumerable().Reverse().TakeLast(60))
            {
                var b = new Button { Width = 24, Height = 28, Background = Brushes.Transparent, Content = new Ellipse { Width = 13, Height = 13, Fill = Model.Accuses(i) ? Wax : Dim }, ToolTip = Words.Title(i) + "\n" + Words.When(i.Time) };
                AutomationProperties.SetName(b, Words.Title(i) + "، " + Words.When(i.Time)); b.Click += (_, _) => Go(Page.What, Question.Latest, i);
                Canvas.SetLeft(b, X(i.Time.ToLocalTime()) - 12); c.Children.Add(b);
            }
        }
        c.SizeChanged += (_, _) => Lay();
        return new Border { Child = Stack(head, c), BorderBrush = Edge, BorderThickness = new(0, 1, 0, 0), Padding = new(36, 12, 36, 10) };
    }

    // ---- timeline

    FrameworkElement Timeline()
    {
        var filter = Choices(T("النوع", "Kind"), kind, k => { kind = k; shown = 100; Draw(); }, (0, T("الكل", "All")), (1, T("خطف الشاشة", "Taking the screen")), (2, T("شباك أسود", "Black windows")), (3, T("نوم وصحيان", "Sleep and wake")));
        var list = model.All.Where(i => (kind == 0 || (kind == 1 ? i.Kind == IncidentKind.Steal : kind == 2 ? i.Kind == IncidentKind.Flash : i.Kind is IncidentKind.Wake or IncidentKind.Blocker)) && (only == null || string.Equals(i.App, only, StringComparison.OrdinalIgnoreCase))).ToList();
        var p = Stack(Title(T("الخط الزمني", "Timeline"), 42).At(0, 0, 0, 10), filter);
        if (only != null) p.Children.Add(Link(T($"بنعرض {only} بس. اعرض الكل", $"Showing only {only}. Show all"), () => { only = null; Draw(); }));
        if (list.Count == 0) p.Children.Add(Text(T("مفيش حاجة هنا لحد دلوقتي.", "Nothing here so far."), 16, Dim).At(0, 20));
        foreach (var d in list.Take(shown).GroupBy(i => i.Time.ToLocalTime().Date))
        {
            p.Children.Add(Text(Words.Day(d.Key), 17, null, true).At(0, 20, 0, 4));
            foreach (var i in d)
            {
                var t = i.Time.ToLocalTime(); var r = new DockPanel();
                var h = Text(t.ToString("h:mm") + " " + (t.Hour < 12 ? T("ص", "AM") : T("م", "PM")), 15, Dim); h.Width = 84; DockPanel.SetDock(h, Dock.Left); r.Children.Add(h);
                var dot = new Ellipse { Width = 11, Height = 11, Fill = Model.Accuses(i) ? Wax : Dim, Margin = new(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(dot, Dock.Left); r.Children.Add(dot);
                var from = Text(i.Kind == IncidentKind.Steal ? T("من ", "from ") + i.Victim : i.Task != null ? System.IO.Path.GetFileName(i.Task) : i.Script != null ? System.IO.Path.GetFileName(i.Script) : "", 14, Dim).At(16); DockPanel.SetDock(from, Dock.Right); r.Children.Add(from);
                r.Children.Add(Text(i is { Kind: IncidentKind.Steal, Confidence: Confidence.None } ? T($"{Words.Name(i)} ظهر، ومش متأكدين", $"{Words.Name(i)} came up, not sure why") : Words.Title(i)));
                var b = new Button { Content = r, Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new(8, 8, 8, 8) };
                AutomationProperties.SetName(b, Words.Title(i) + "، " + Words.When(i.Time)); b.Click += (_, _) => Go(Page.What, Question.Latest, i);
                p.Children.Add(new Border { Child = b, BorderBrush = Edge, BorderThickness = new(0, 0, 0, 1) });
            }
        }
        if (list.Count > shown) p.Children.Add(Button(T("اعرض أكتر", "Show more"), () => { shown += 200; Draw(); }).At(0, 16));
        return Scroll(p.At(36, 4, 36, 24));
    }

    // ---- suspects

    FrameworkElement Suspects()
    {
        var all = model.Suspects(); var top = all.Take(5).ToList();
        if (top.Count == 0) return Scroll(Stack(Title(T("الطابور فاضي", "The line-up is empty"), 42), Text(T("محدش ضايقك في آخر 7 أيام.", "Nobody has bothered you in the last 7 days."), 17)).At(36, 4, 36, 24));
        // The worst stands in the middle.
        var order = new List<Suspect>(); foreach (var (s, n) in top.Select((s, n) => (s, n))) if (n % 2 == 0) order.Add(s); else order.Insert(0, s);
        const double High = 250; double max = top[0].Count;
        var wall = new Grid { Height = High + 90, ClipToBounds = true };
        for (int n = 0; n < 8; n++) wall.Children.Add(new Border { Height = 1, Background = Edge, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 10 + n * 44) });
        var people = new Grid { Margin = new(24, 0, 24, 0) };
        foreach (var s in order)
        {
            people.ColumnDefinitions.Add(new()); bool worst = s == top[0]; var name = Words.Name(s.App, s.Path); double size = worst ? 118 : 88;
            var body = new Border { Width = size, Height = Math.Max(size * .62, High * s.Count / max), CornerRadius = new(18, 18, 0, 0), Background = worst ? Wax : Dark ? Lamp : Mist };
            var icon = Native.Icon(s.Path); body.Child = icon != null ? new Image { Source = icon, Width = size * .42, Height = size * .42 } : new TextBlock { Text = name[..1].ToUpperInvariant(), FontFamily = Look.Plain, FontSize = size * .3, FontWeight = FontWeights.Bold, Foreground = worst || Dark ? Light : Night, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var label = Stack(Text(name, 15, null, true), Text(Words.Times(s.Count), 14, Dim)); foreach (TextBlock t in label.Children) { t.TextAlignment = TextAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }
            var b = new Button { VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Transparent, Content = Stack(new Border { Child = label, Background = Back, Padding = new(6, 0, 6, 2), HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 6) }, body) };
            AutomationProperties.SetName(b, name + "، " + Words.Times(s.Count)); b.Click += (_, _) => { only = s.App; Go(Page.Timeline); };
            Grid.SetColumn(b, people.ColumnDefinitions.Count - 1); people.Children.Add(b);
        }
        people.Margin = new(24, 0, 24, 10); wall.Children.Add(people); wall.Children.Add(new Border { Height = 10, Background = Dark ? Lamp : Ink, VerticalAlignment = VerticalAlignment.Bottom });
        var w = top[0]; var wn = Words.Name(w.App, w.Path);
        return Scroll(Stack(
            Title(T($"{wn} أكتر واحد ضايقك", $"{wn} bothered you the most"), 42),
            Text(T($"{Words.Times(w.Count)} في آخر 7 أيام. دوس على أي واحد تشوف عمل إيه.", $"{Words.Times(w.Count)} in the last 7 days. Click anyone to see what they did."), 16, Dim).At(0, 2, 0, 18),
            wall,
            Buttons(Button(T("عمل إيه؟", "What did it do?"), () => { only = w.App; Go(Page.Timeline); }, true), Actions.CanClose(w.Path) && Native.Running(w.Path).Count > 0 ? Button(T("اقفله", "Close it"), () => CloseApp(w.Path, wn)) : null, Button(T("تجاهله", "Ignore it"), () => Ignore(w.App, wn))).At(0, 20)).At(36, 4, 36, 24));
    }

    // ---- changes

    FrameworkElement Changes()
    {
        var p = Stack(Title(T("اللي غيّرته", "Your changes"), 42), Text(T("كل حاجة عملتها من هنا، وزرار يرجّعها زي ما كانت.", "Everything you changed from here, with a button to put it back."), 16, Dim).At(0, 2, 0, 16));
        if (model.Settings.Changes.Count == 0) p.Children.Add(Text(T("لسه ما غيّرتش حاجة.", "You have not changed anything yet."), 16));
        foreach (var c in model.Settings.Changes.Take(100))
        {
            var r = new DockPanel(); UIElement end = c.Undone is { } u ? Text(T("رجعت ", "Put back ") + Words.When(u), 14, Dim) : Button(Words.Back(c.Kind), () => Undo(c));
            if (end is Button b) AutomationProperties.SetName(b, Words.Back(c.Kind) + ": " + c.Name);
            DockPanel.SetDock(end, Dock.Right); r.Children.Add(end); var t = Stack(Text(Words.Change(c), 15, c.Undone == null ? Ink : Dim, true), Text(Words.When(c.Time), 14, Dim)); t.ToolTip = c.Target; r.Children.Add(t);
            p.Children.Add(new Border { Child = r, BorderBrush = Edge, BorderThickness = new(0, 0, 0, 1), Padding = new(0, 10, 0, 6) });
        }
        return Scroll(p.At(36, 4, 36, 24));
    }

    // ---- settings

    FrameworkElement SettingsPage()
    {
        var s = model.Settings;
        FrameworkElement Row(string title, FrameworkElement e) => Stack(Text(title, 16, null, true).At(0, 0, 0, 8), e).At(0, 0, 0, 20);
        void Set(Action<UserSettings> a) { model.Edit(a); Draw(); }
        var watch = Buttons(watching ? Button(T("وقّف المراقبة", "Stop watching"), async () => { model.StopWatching(); for (int i = 0; i < 25 && model.Watching; i++) await Task.Delay(200); watching = model.Watching; Draw(); }) : Button(T("شغّل المراقبة", "Start watching"), StartWatching, true));
        return Scroll(Stack(
            Title(T("الإعدادات", "Settings"), 42).At(0, 0, 0, 14),
            Row(T("اللغة", "Language"), Choices(T("اللغة", "Language"), s.Language, v => Set(x => x.Language = v), ("auto", T("زي الويندوز", "Same as Windows")), ("ar", "العربية"), ("en", "English"))),
            Row(T("الشكل", "Look"), Choices(T("الشكل", "Look"), s.Theme, v => Set(x => x.Theme = v), ("auto", T("زي الويندوز", "Same as Windows")), ("dark", T("غامق", "Dark")), ("light", T("فاتح", "Light")))),
            Row(T("السجل يفضل قد إيه؟", "How long to keep the history?"), Choices(T("مدة السجل", "History length"), s.KeepDays, v => Set(x => x.KeepDays = v), (7, T("7 أيام", "7 days")), (14, T("14 يوم", "14 days")), (30, T("30 يوم", "30 days")))),
            Row(watching ? T("المراقبة شغالة", "Watching") : T("المراقبة واقفة", "Not watching"), Stack(Check(T("يبدأ مع الويندوز", "Start with Windows"), T("المراقب خفيف وبيقعد جنب الساعة", "The recorder is light and stays next to the clock"), Startup.On, async v => { var r = await Work(() => Actions.SetStartup(v)); if (r != Outcome.Done) { Draw(false); Say(Words.Problem(r)); } }), watch)),
            s.Ignored.Count == 0 ? null : Row(T("برامج متجاهَلة", "Ignored programs"), Buttons(s.Ignored.Select(a => Button(a + "  " + T("رجّعه", "stop ignoring"), () => Unignore(a))).ToArray())),
            Row(T("التحديث", "Updates"), Stack(Check(T("دوّر على نسخة جديدة كل يوم", "Look for a new version every day"), T("بيسأل GitHub بس، ومش بيبعت أي بيانات عنك", "Only asks GitHub, and sends nothing about you"), s.CheckUpdates, v => model.Edit(x => x.CheckUpdates = v)), Buttons(Button(T("دوّر دلوقتي", "Look now"), async () => await LookForUpdate(true))))),
            Row(T("بتجرّب البرنامج لنا؟", "Trying this out for us?"), Stack(Text(T("انسخ تقرير فيه أرقام بس، من غير أسامي برامجك، وابعته لنا لو حابب.", "Copy a report with numbers only, without the names of your programs, and send it to us if you like."), 15, Dim).At(0, 0, 0, 8), Buttons(Button(T("انسخ التقرير", "Copy the report"), () => { Clipboard.SetText(Report()); Say(T("التقرير اتنسخ.", "The report is copied.")); })))),
            Row(T("مسح السجل", "Clear the history"), Stack(Text(T("بيمسح كل الحوادث المسجلة من على الجهاز، ومفيش رجوع فيه. اللي غيّرته مش بيتأثر.", "Removes every recorded incident from this PC and cannot be undone. Your changes are not affected."), 15, Dim).At(0, 0, 0, 8), Buttons(Button(T("امسح السجل", "Clear the history"), ClearHistory)))),
            Row(T("الاختصار", "Shortcut"), Text(T("Ctrl+Alt+W يفتح آخر حاجة حصلت من أي مكان، طول ما المراقبة شغالة.", "Ctrl+Alt+W opens the latest thing that happened from anywhere, while the recorder runs."), 15, Dim)),
            Row(T("عن البرنامج", "About"), Text(T("نسخة ", "Version ") + typeof(MainWindow).Assembly.GetName().Version.ToString(3) + T("، مجاني ومفتوح المصدر برخصة GPL-3.0. مفيش حساب، ومش بنبعت أي بيانات عنك.", ", free and open source under GPL-3.0. No account, and no data is sent."), 15, Dim))).At(36, 4, 36, 24));
    }

    // ---- updates

    Release update; double? downloading; readonly Updates updates = Updates.OnGitHub();

    FrameworkElement NewVersion()
    {
        var row = new DockPanel(); var b = Button(downloading is { } d ? $"{d:0%}" : Startup.Installed ? T("حدّث", "Update") : T("صفحة التحميل", "Download page"), GetUpdate, true).At(16); b.IsEnabled = downloading == null; DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
        var t = Text(T($"فيه نسخة جديدة: {update.Version}", $"There is a new version: {update.Version}"), 15, null, true); t.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(t);
        return new Border { Child = row, Background = Soft, Padding = new(24, 10, 24, 10) };
    }

    async Task LookForUpdate(bool asked)
    {
        try { update = await updates.Newer(); model.Edit(s => s.LastCheck = DateTime.UtcNow); if (update != null) Draw(false); else if (asked) Say(T("عندك آخر نسخة.", "You have the newest version.")); }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { if (asked) Say(T("ما قدرناش نوصل لـ GitHub. اتأكد من النت وجرّب تاني.", "We could not reach GitHub. Check the internet and try again.")); }
    }

    async void GetUpdate()
    {
        if (!Startup.Installed) { using var p = Process.Start(new ProcessStartInfo(update.Page.AbsoluteUri) { UseShellExecute = true }); return; }
        downloading = 0; Draw(false);
        try
        {
            using var f = await updates.Download(update, System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WhoDidThat-update"), p => { if (p - downloading >= .02) { downloading = p; Draw(false); } });
            await Task.Run(() => Updates.Start(f.Name)); // the installer closes this window, updates and opens it again
        }
        catch (System.ComponentModel.Win32Exception) { Say(Words.Problem(Outcome.Declined)); }
        catch (System.IO.InvalidDataException) { Say(T("الملف اللي نزل مش سليم، فمسحناه وما شغّلناهوش.", "The downloaded file was not intact, so it was deleted and not started.")); }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or OperationCanceledException or System.IO.IOException) { Say(T("التحميل ما كملش. جرّب تاني.", "The download did not finish. Try again.")); }
        downloading = null; Draw(false);
    }

    /// <summary>For people who try the program: numbers only, no program names.</summary>
    string Report()
    {
        string health = "no history"; try { using var s = new Store(model.Place.History, readOnly: true); var h = s.Health(); health = $"hours {h.Hours:0.0}, cpu {h.CpuPercent:0.00}%, memory {h.PeakMb:0} MB, runs {h.Runs}, crashes {h.Crashes}, errors {h.Errors}\nfocus: " + string.Join(", ", s.Counts().Select(c => $"{c.Key} {c.Value}")); } catch (Microsoft.Data.Sqlite.SqliteException) { }
        return $"Who Did That {Updates.Mine}, Windows {Environment.OSVersion.Version}, installed {Startup.Installed}, admin recorder {Startup.AsAdmin}\n{health}\nincidents: " + string.Join(", ", model.All.GroupBy(i => $"{i.Kind} {i.Confidence}").Select(g => $"{g.Key} {g.Count()}")) + $"\nmarked wrong: {model.Settings.Wrong.Count}, ignored: {model.Settings.Ignored.Count}, changes: {model.Settings.Changes.Count}";
    }

    // ---- what the buttons do

    void Changed(ChangeKind kind, string target, string name)
    {
        model.Remember(kind, target, name); var c = model.Settings.Changes[0]; Draw(false);
        Say(Words.Change(c), Words.Back(kind), () => Undo(c));
    }

    async Task<Outcome> Work(Func<Task<Outcome>> a)
    {
        if (working) return Outcome.Failed;
        working = true; IsEnabled = false; System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.AppStarting;
        try { return await a(); } finally { working = false; IsEnabled = true; System.Windows.Input.Mouse.OverrideCursor = null; }
    }

    async void StopTask(string task) { var r = await Work(() => Actions.SetTask(task, false)); if (r == Outcome.Done) Changed(ChangeKind.TaskOff, task, System.IO.Path.GetFileName(task)); else Say(Words.Problem(r)); }
    async void CloseApp(string path, string name) { var r = await Work(() => Actions.Close(path)); if (r == Outcome.Done) Changed(ChangeKind.Closed, path, name); else Say(Words.Problem(r)); }
    async void StopWake(string device) { var r = await Work(() => Actions.SetWake(device, false)); if (r == Outcome.Done) { devices = Actions.WakeDevices(); Changed(ChangeKind.WakeOff, device, device); } else Say(Words.Problem(r)); }
    async void AskBlockers()
    {
        List<Blocker> found = null; var r = await Work(async () => { var (o, f) = await Actions.SleepBlockers(); found = f; return o; });
        if (r == Outcome.Done) { blockers = found; devices = null; Draw(false); } else Say(Words.Problem(r));
    }

    void Ignore(string app, string name) { model.Edit(s => { if (!s.Ignored.Contains(app, StringComparer.OrdinalIgnoreCase)) s.Ignored.Add(app); }); chosen = null; Changed(ChangeKind.Ignored, app, name); }
    void Unignore(string app)
    {
        model.Edit(s => { s.Ignored.RemoveAll(x => string.Equals(x, app, StringComparison.OrdinalIgnoreCase)); foreach (var c in s.Changes.Where(c => c.Kind == ChangeKind.Ignored && c.Undone == null && string.Equals(c.Target, app, StringComparison.OrdinalIgnoreCase))) c.Undone = DateTime.UtcNow; }); Draw(false);
    }

    void Wrong(Incident i)
    {
        var key = UserSettings.Key(i); model.Edit(s => s.Wrong.Add(key)); chosen = null; Draw(false);
        Say(T("شكراً، شلنا الحكم ده من عندك.", "Thanks, that verdict is gone."), T("رجّعه", "Bring it back"), () => { model.Edit(s => s.Wrong.Remove(key)); Go(Page.What, Question.Latest, i); });
    }

    async void Undo(Change c)
    {
        if (c.Kind == ChangeKind.Ignored) { Unignore(c.Target); Say(T("رجع زي ما كان.", "It is back as it was.")); return; }
        var r = await Work(() => c.Kind switch { ChangeKind.TaskOff => Actions.SetTask(c.Target, true), ChangeKind.WakeOff => Actions.SetWake(c.Target, true), _ => Task.FromResult(Actions.Reopen(c.Target)) });
        if (r != Outcome.Done) { Say(Words.Problem(r)); return; }
        model.Forgive(c); if (devices != null) devices = Actions.WakeDevices(); Draw(false); Say(T("رجع زي ما كان.", "It is back as it was."));
    }

    void ClearHistory()
    {
        var q = MessageBox.Show(this, T("هنمسح كل الحوادث المسجلة، ومش هتقدر ترجّعها. تمام؟", "Every recorded incident will be removed for good. Go ahead?"), Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, Arabic ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0);
        if (q != MessageBoxResult.Yes) return;
        model.Edit(s => { s.ClearedBefore = DateTime.UtcNow; s.Wrong.Clear(); }); Draw(false);
        Say(watching ? T("السجل اتمسح.", "The history is cleared.") : T("السجل اختفى من هنا، وهيتمسح من الجهاز أول ما المراقبة تشتغل.", "The history is hidden now, and is removed from the PC when the recorder next runs."));
    }
}
