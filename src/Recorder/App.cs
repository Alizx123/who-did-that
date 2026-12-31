using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;
using WhoDidThat.Core;

namespace WhoDidThat.Recorder;

/// <summary>The lamp next to the clock: starts the recorders, and lights up when something happened.</summary>
class App : ApplicationContext
{

    readonly Store store; readonly Place place; readonly bool admin;
    readonly BlockingCollection<Action> work = []; readonly Thread writer;
    readonly NotifyIcon lamp = new(); readonly System.Windows.Forms.Timer minute = new() { Interval = 60_000 };
    readonly double awakeAtStart = Win.Awake(); readonly SynchronizationContext ui;
    StartsTrace starts; FocusRecorder focus; PowerRecorder power;
    UserSettings settings; readonly EventWaitHandle changed; readonly RegisteredWaitHandle waiting; readonly Hotkey hotkey;
    bool lit, paused, arabic; int minutes; double pausedFor, pausedAt;

    public App(Store store, Place place, bool admin)
    {
        this.store = store; this.place = place; this.admin = admin;
        ui = new WindowsFormsSynchronizationContext();
        Application.ThreadException += (_, e) => Failed("ui", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { try { store.Error("fatal", (Exception)e.ExceptionObject); } catch { } };
        Load();
        changed = Signals.Event(place.Name + "-changed");
        waiting = ThreadPool.RegisterWaitForSingleObject(changed, (_, _) => ui.Post(_ => { Load(); Draw(); Menu(); Clean(); }, null), null, -1, false);
        hotkey = new Hotkey(Open); if (!hotkey.Works) Failed("hotkey", new InvalidOperationException());
        store.Begin(DateTime.UtcNow, DateTime.UtcNow.AddMilliseconds(-Environment.TickCount64), Environment.ProcessorCount);
        writer = new Thread(() => { foreach (var a in work.GetConsumingEnumerable()) try { a(); } catch (Exception ex) { Failed("store", ex); } }) { IsBackground = true };
        writer.Start();
        SystemEvents.PowerModeChanged += OnPower; SystemEvents.UserPreferenceChanged += OnTheme;
        lamp.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Open(); };
        minute.Tick += (_, _) => Minute(); minute.Start();
        Resume(); Menu(); Minute(); lamp.Visible = true;
    }

    void Resume()
    {
        paused = false;
        if (pausedAt > 0) pausedFor += Win.Awake() - pausedAt;
        pausedAt = 0;
        if (admin) try { starts = new StartsTrace(ex => Failed("starts", ex)); } catch (Exception ex) { Failed("starts", ex); }
        focus = new FocusRecorder(starts, (v, t) => Later(() => store.Count(v, t)), ex => Failed("focus", ex));
        power = new PowerRecorder(store, () => settings, admin, ex => Failed("power", ex));
        focus.Start(Report); power.Start(Report);
        Draw();
    }

    void Pause() { paused = true; pausedAt = Win.Awake(); focus?.Dispose(); power?.Dispose(); starts?.Dispose(); focus = null; power = null; starts = null; Draw(); }

    void Later(Action a) { if (!work.IsAddingCompleted) work.Add(a); }
    void Failed(string place, Exception ex) => Later(() => store.Error(place, ex));

    void Report(Incident i) => Later(() =>
    {
        if (i.Task == null && i.Kind is IncidentKind.Steal or IncidentKind.Flash && i.StartedBy == "svchost")
            try { i.Task = TaskFinder.Find(i); } catch (Exception ex) { Failed("tasks", ex); }
        if (i.Id == 0) store.Add(i); else store.Update(i);
        // Old wakes read from the log and normal things like a video keeping the screen on are no news.
        bool news = i.Kind == IncidentKind.Flash || i is { Kind: IncidentKind.Steal, Confidence: not Confidence.None } || (i is { Kind: IncidentKind.Wake, Why: "device" or "timer" } && DateTime.UtcNow - i.Time < TimeSpan.FromMinutes(10));
        if (news && !settings.Hides(i)) ui.Post(_ => { lit = true; Draw(); }, null);
    });

    void Minute()
    {
        focus?.Tidy(); starts?.Tidy();
        if (minutes % 360 == 0) Clean();
        if (minutes++ % 5 == 0 || minutes == 2) Beat();
    }

    void Load() { settings = UserSettings.Load(place.Settings); arabic = (settings.Language is "ar" or "en" ? settings.Language : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) == "ar"; }

    void Clean()
    {
        var s = settings;
        Later(() => { store.Clean(DateTime.UtcNow.AddDays(-s.KeepDays)); if (s.ClearedBefore is { } c) store.Forget(c); });
    }

    /// <summary>Opens the window, which shows the latest incident first. Always with the user's own rights, also when this runs as admin.</summary>
    void Open()
    {
        lit = false; Draw();
        try
        {
            var exe = Path.Combine(AppContext.BaseDirectory, "WhoDidThat.exe");
            using var p = admin ? Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{exe}\"") : Process.Start(exe, place.Arguments);
        }
        catch (Exception ex) { Failed("open", ex); }
    }

    void Beat()
    {
        using var me = Process.GetCurrentProcess();
        double awake = (paused ? pausedAt : Win.Awake()) - awakeAtStart - pausedFor, cpu = me.TotalProcessorTime.TotalSeconds, mb = me.WorkingSet64 / 1048576.0;
        Later(() => store.Beat(DateTime.UtcNow, awake, cpu, mb));
    }

    void OnPower(object s, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) power?.Resumed(); }
    void OnTheme(object s, UserPreferenceChangedEventArgs e) => ui.Post(_ => Draw(), null);

    string T(string ar, string en) => arabic ? ar : en;

    void Draw()
    {
        bool light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1;
        using var s = typeof(App).Assembly.GetManifestResourceStream($"{(paused ? "pause" : lit ? "on" : "off")}-{(light ? "light" : "dark")}");
        var old = lamp.Icon; lamp.Icon = new Icon(s, SystemInformation.SmallIconSize); old?.Dispose();
        lamp.Text = paused ? T("مين عمل كده؟ متوقف مؤقتاً", "Who Did That: paused") : lit ? T("حصلت حادثة، دوس عشان تعرف مين", "Something happened. Click to see who") : T("مين عمل كده؟ بيراقب", "Who Did That: watching");
    }

    void Menu()
    {
        var m = new ContextMenuStrip { RightToLeft = arabic ? RightToLeft.Yes : RightToLeft.No };
        m.Items.Add(new ToolStripMenuItem(T("إيه اللي حصل؟", "What happened?"), null, (_, _) => Open()) { ShortcutKeyDisplayString = "Ctrl+Alt+W" });
        m.Items.Add(paused ? T("كمّل المراقبة", "Resume") : T("وقّف مؤقتاً", "Pause"), null, (_, _) => { if (paused) Resume(); else Pause(); Menu(); });
        // The installed task can only be changed by an admin; without that the window's settings page asks for it.
        if (admin || !Startup.Installed)
            m.Items.Add(new ToolStripMenuItem(T("ابدأ مع الويندوز", "Start with Windows"), null, (_, _) => { try { if (Startup.Installed) Startup.SetTask(!Startup.On); else Startup.SetRunKey(!Startup.On); } catch (Exception ex) { Failed("autostart", ex); } Menu(); }) { Checked = Startup.On });
        // As admin this program writes nothing in the user's folders.
        if (!admin) m.Items.Add(arabic ? "English" : "العربية", null, (_, _) => { settings = UserSettings.Edit(place.Settings, s => s.Language = arabic ? "en" : "ar"); Load(); Draw(); Menu(); });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(T("خروج", "Exit"), null, (_, _) => ExitThread());
        var old = lamp.ContextMenuStrip; lamp.ContextMenuStrip = m;
        if (old != null) ui.Post(_ => old.Dispose(), null); // it may still be closing
    }

    bool closed;
    protected override void Dispose(bool disposing)
    {
        if (disposing && !closed)
        {
            closed = true; lamp.Visible = false; minute.Stop();
            SystemEvents.PowerModeChanged -= OnPower; SystemEvents.UserPreferenceChanged -= OnTheme;
            waiting.Unregister(null); changed.Dispose(); hotkey.Dispose();
            Beat(); if (!paused) Pause();
            Later(store.End); work.CompleteAdding(); writer.Join(5000);
            store.Dispose(); lamp.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>Ctrl+Alt+W: "it happened just now!". Windows calls only for this one combination; no other key is seen.</summary>
sealed class Hotkey : NativeWindow, IDisposable
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RegisterHotKey(nint h, int id, uint mods, uint key);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterHotKey(nint h, int id);
    readonly Action pressed;
    public bool Works { get; }
    public Hotkey(Action pressed) { this.pressed = pressed; CreateHandle(new CreateParams()); Works = RegisterHotKey(Handle, 1, 0x4003, 'W'); }
    protected override void WndProc(ref Message m) { if (m.Msg == 0x312) pressed(); base.WndProc(ref m); }
    public void Dispose() { UnregisterHotKey(Handle, 1); DestroyHandle(); }
}
