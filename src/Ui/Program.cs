// WhoDidThat                      open the window
// WhoDidThat --data <folder>      use another history (tests)
// WhoDidThat --admin <pipe> <verb> [target]   the small part that needs admin; started by the window itself
// WhoDidThat --shots <folder>     draw every page to a picture and close (for the docs and for checking the look)
using System.Windows;
using WhoDidThat.Core;

namespace WhoDidThat.Ui;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--admin", var pipe, var verb, ..]) return AdminPart.Run(pipe, verb, args.ElementAtOrDefault(3));
        var place = new Place(args);
        int shots = Array.IndexOf(args, "--shots");
        using var show = Signals.Event(place.Name + "-show");
        using var single = new Mutex(true, place.Name + "-window", out bool first);
        if (!first && shots < 0) { Native.AllowSetForegroundWindow(-1); show.Set(); return 0; }

        var app = new App(); app.InitializeComponent();
        var window = new MainWindow(new Model(place));
        if (shots >= 0) { Shots.Take(window, args[shots + 1]); return 0; }
        var wait = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => window.Dispatcher.BeginInvoke(window.ComeBack), null, -1, false);
        app.DispatcherUnhandledException += (_, e) => { e.Handled = true; window.Say(Look.T("حصلت مشكلة والحاجة دي ما كملتش: ", "Something went wrong and this did not finish: ") + e.Exception.Message); };
        app.Run(window);
        wait.Unregister(null);
        return 0;
    }
}
