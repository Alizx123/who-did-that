// WhoDidThat-Setup.exe                 the installer
// WhoDidThat-Setup.exe /silent         install or update without a window. Extra: /noadmin /noautostart /desktop /open
// uninstall.exe [/silent] [/history]   remove; /history also removes the recorded history and settings
// Exit codes: 0 done, 1 failed (nothing was changed or everything was put back)
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace WhoDidThat.Setup
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool Has(string a) { return args.Contains(a, StringComparer.OrdinalIgnoreCase); }
            bool remove = !Work.HasPayload;
            bool first; using (var one = new Mutex(true, @"Global\WhoDidThat-Setup", out first))
            {
                if (!first) return 1;
                int shots = Array.IndexOf(args, "/shots"); // for checking the look; changes nothing
                if (shots >= 0) { new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; SetupWindow.Shots(args[shots + 1]); return 0; }
                if (Has("/silent"))
                {
                    try
                    {
                        if (remove) { Work.Uninstall(Has("/history"), _ => { }); Work.RemoveSelf(); }
                        else
                        {
                            var o = Options.Current(); if (Has("/noadmin")) o.Admin = false; if (Has("/noautostart")) o.Autostart = false; if (Has("/desktop")) o.Desktop = true;
                            Work.Install(o, _ => { }, CancellationToken.None); if (Has("/open")) Work.OpenApp();
                        }
                        return 0;
                    }
                    catch (Exception ex) { Work.Log(ex); return 1; }
                }
                new Application { ShutdownMode = ShutdownMode.OnMainWindowClose }.Run(new SetupWindow(remove));
                return 0;
            }
        }
    }
}
