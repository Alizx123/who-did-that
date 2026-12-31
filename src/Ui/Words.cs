using System.Diagnostics;
using WhoDidThat.Core;
using static WhoDidThat.Ui.Look;

namespace WhoDidThat.Ui;

/// <summary>Turns an incident into plain sentences.</summary>
static class Words
{
    static readonly Dictionary<string, string> names = [];

    /// <summary>"Google Chrome" instead of "chrome", taken from the program file itself.</summary>
    public static string Name(string app, string path)
    {
        if (app == null) return T("برنامج مش معروف", "An unknown program");
        if (Actions.PartOfWindows(path)) return app;
        if (names.TryGetValue(path, out var n)) return n;
        try { n = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return names[path] = string.IsNullOrEmpty(n) || n.Length > 40 ? app : n;
    }
    public static string Name(Incident i) => Name(i.App, i.Path);

    public static string Starter(string s) => s?.ToLowerInvariant() switch
    {
        null => T("مش معروف", "Not known"),
        "svchost" or "services" => T("الويندوز نفسه (خدمة أو مهمة)", "Windows itself (a service or a task)"),
        "explorer" => T("اتفتح من الويندوز (Start أو سطح المكتب أو بداية التشغيل)", "Windows (Start, the desktop or startup)"),
        _ => s,
    };

    public static string Title(Incident i) { var n = Name(i); return i switch
    {
        { Kind: IncidentKind.Steal, Confidence: Confidence.Sure } => T($"{n} خطف الشاشة", $"{n} took the screen"),
        { Kind: IncidentKind.Steal, Confidence: Confidence.Likely } => T($"غالباً {n} خطف الشاشة", $"{n} probably took the screen"),
        { Kind: IncidentKind.Steal } => T("مش قادرين نحدد", "We can't tell"),
        { Kind: IncidentKind.Flash } => T($"{n} فتح شباك أسود وقفله", $"{n} opened a black window and closed it"),
        { Kind: IncidentKind.Wake, Why: "power button" } => T("انت صحّيت الجهاز", "You woke the PC"),
        { Kind: IncidentKind.Wake, App: not null } => T("جهاز أو مؤقت صحّى الكمبيوتر", "A device or timer woke the PC"),
        { Kind: IncidentKind.Wake } => T("الويندوز ما سجّلش مين", "Windows did not record who"),
        _ => T($"{n} مانع الجهاز ينام", $"{n} keeps the PC awake"),
    }; }

    public static string Story(Incident i) => i switch
    {
        { Kind: IncidentKind.Steal, Confidence: Confidence.None } => T($"{Name(i)} ظهر بعد كليك أو Enter منك على طول. ممكن تكون انت اللي فتحته.", $"{Name(i)} came up right after a click or Enter. You may have opened it yourself."),
        { Kind: IncidentKind.Steal, Fullscreen: true } => T("ظهر فوق برنامج مالي الشاشة، ومن غير ما تبدّل بنفسك.", "It came up over a full-screen program, and you did not switch."),
        { Kind: IncidentKind.Steal, Confidence: Confidence.Sure } => T("ظهر قدامك ومحدش لمس الماوس أو الكيبورد.", "It came to the front while nobody touched the mouse or keyboard."),
        { Kind: IncidentKind.Steal } => T("ظهر وانت بتكتب أو بتحرّك الماوس، ومفيش دليل إنك فتحته.", "It came up while you were typing or moving the mouse, with no sign that you opened it."),
        { Kind: IncidentKind.Flash } => T("الشباك الأسود ده برنامج بيشتغل بسرعة ويقفل. غالباً مش خطر، بس ده صاحبه.", "A black window like this is a program that runs and closes quickly. It is usually harmless, and this is its owner."),
        { Kind: IncidentKind.Wake, Why: "power button" } => T("الجهاز صحي بزرار الباور.", "The PC woke up by its power button."),
        { Kind: IncidentKind.Wake, App: not null } => T($"الويندوز سجّل السبب: {i.App}", $"Windows recorded the reason: {i.App}"),
        { Kind: IncidentKind.Wake } => T("الجهاز صحي، بس الويندوز نفسه مش عارف السبب.", "The PC woke up, but Windows itself does not know why."),
        _ => T("طول ما هو شغال، الجهاز مش هينام لوحده.", "While it runs, the PC will not go to sleep by itself."),
    };

    public static string Proof(Incident i) => i.Why switch
    {
        "came over a full-screen window without a switch" => T("طلع فوق الـ full screen من غير Alt+Tab ولا زرار ويندوز", "Came over full screen without Alt+Tab or the Windows key"),
        "nobody touched the mouse or keyboard" => T("مفيش كليك ولا ضغطة قبلها", "No click or key press before it"),
        "came up while typing or moving the mouse, without a switch" => T("مفيش Alt+Tab ولا كليك على شريط المهام قبلها", "No Alt+Tab or taskbar click before it"),
        "a click or Enter just before may have opened it" => T("كان فيه كليك أو Enter قبلها على طول", "There was a click or Enter right before it"),
        "console window" => T("شفنا الشباك وهو بيفتح وبيقفل", "We saw the window open and close"),
        "power button" or "device" or "timer" or "not recorded by Windows" => T("سجل الويندوز", "The Windows log"),
        _ => T("الويندوز قالنا", "Windows told us"),
    };

    public static string Sure(Confidence c) => c switch { Confidence.Sure => T("متأكدين", "Sure"), Confidence.Likely => T("غالباً", "Probably"), _ => T("مش متأكدين", "Not sure") };

    public static string Times(int n) => Arabic ? n switch { 1 => "مرة واحدة", 2 => "مرتين", <= 10 => $"{n} مرات", _ => $"{n} مرة" } : n == 1 ? "once" : $"{n} times";

    public static string When(DateTime utc)
    {
        var t = utc.ToLocalTime(); var ago = DateTime.Now - t;
        if (ago < TimeSpan.FromMinutes(2)) return T("دلوقتي حالاً", "Just now");
        var hour = t.ToString("h:mm", System.Globalization.CultureInfo.InvariantCulture) + " " + (t.Hour < 12 ? T("صباحاً", "AM") : T("مساءً", "PM"));
        return Day(t) + T("، ", ", ") + hour;
    }
    static readonly string[] days = ["الأحد", "الاتنين", "التلات", "الأربع", "الخميس", "الجمعة", "السبت"];
    public static string Day(DateTime t) => t.Date == DateTime.Today ? T("النهارده", "Today") : t.Date == DateTime.Today.AddDays(-1) ? T("امبارح", "Yesterday") : T($"{days[(int)t.DayOfWeek]} {t.Day}/{t.Month}", t.ToString("ddd d MMM", System.Globalization.CultureInfo.InvariantCulture));
    public static string Lasted(double s) => s < 1 ? T("أقل من ثانية", "Less than a second") : T($"{s:0.0} ثانية", $"{s:0.0} seconds");

    public static string Change(Change c) => c.Kind switch
    {
        ChangeKind.TaskOff => T($"وقّفت المهمة {c.Name}", $"Stopped the task {c.Name}"),
        ChangeKind.Closed => T($"قفلت {c.Name}", $"Closed {c.Name}"),
        ChangeKind.WakeOff => T($"منعت {c.Name} يصحّي الجهاز", $"Stopped {c.Name} from waking the PC"),
        _ => T($"تجاهلت {c.Name}", $"Ignored {c.Name}"),
    };
    public static string Back(ChangeKind k) => k switch { ChangeKind.TaskOff => T("شغّلها تاني", "Turn it back on"), ChangeKind.Closed => T("افتحه تاني", "Open it again"), ChangeKind.WakeOff => T("اسمح له تاني", "Allow it again"), _ => T("رجّعه", "Stop ignoring") };

    public static string Problem(Outcome o) => o switch
    {
        Outcome.NoWindow => T("البرنامج شغال في الخلفية ومالوش شباك نقفله منه. اقفله من جنب الساعة أو من إعداداته.", "It runs in the background and has no window to close. Close it next to the clock or from its own settings."),
        Outcome.StillOpen => T("طلبنا منه يقفل ولسه فاتح. ممكن يكون بيسألك تحفظ شغلك.", "We asked it to close and it is still open. It may be asking you to save."),
        Outcome.Refused => T("الويندوز ما سمحش بده.", "Windows did not allow this."),
        Outcome.NotFound => T("مش موجود دلوقتي. ممكن يكون اتقفل أو اتشال.", "It is not there now. It may have been closed or removed."),
        Outcome.Declined => T("ما وافقتش على صلاحية الـ Admin، فمفيش حاجة اتغيّرت.", "You did not allow admin rights, so nothing was changed."),
        _ => T("ما نفعش، ومفيش حاجة اتغيّرت.", "It did not work, and nothing was changed."),
    };
}
