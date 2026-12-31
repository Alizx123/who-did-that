using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace WhoDidThat
{
    /// <summary>
    /// How the recorder starts. Installed: a scheduled task, which can run it as admin without asking each time. Not installed: the user's own Run key.
    /// Only an admin can change the task; the user may read and run it.
    /// </summary>
    public static class Startup
    {
        public const string TaskName = "Who Did That";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "WhoDidThat";

        public static string Recorder { get { return Path.Combine(AppContext.BaseDirectory, "WhoDidThatRecorder.exe"); } }
        public static bool Installed { get { return File.Exists(Path.Combine(AppContext.BaseDirectory, "uninstall.exe")); } }

        static dynamic Root() { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect(); return s.GetFolder("\\"); }
        /// <summary>Null when there is no such task.</summary>
        static string Xml() { try { return (string)Root().GetTask(TaskName).Xml; } catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is UnauthorizedAccessException) { return null; } }

        public static bool HasTask { get { return Xml() != null; } }
        public static bool AsAdmin { get { var x = Xml(); return x != null && x.Contains("<RunLevel>HighestAvailable<"); } }

        public static bool On
        {
            get
            {
                if (Installed) { var x = Xml(); return x != null && Trigger(x); }
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return string.Equals(k == null ? null : k.GetValue(RunName) as string, "\"" + Recorder + "\"", StringComparison.OrdinalIgnoreCase);
            }
        }
        static bool Trigger(string xml)
        {
            var x = System.Xml.Linq.XDocument.Parse(xml); var ns = x.Root.Name.Namespace; var t = x.Root.Element(ns + "Triggers");
            t = t == null ? null : t.Element(ns + "LogonTrigger"); return t != null && (string)t.Element(ns + "Enabled") != "false";
        }

        /// <summary>For a copy that is not installed.</summary>
        public static void SetRunKey(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) if (on) k.SetValue(RunName, "\"" + Recorder + "\""); else k.DeleteValue(RunName, false);
        }

        /// <summary>Admin only. Changes just whether it starts by itself.</summary>
        public static void SetTask(bool on)
        {
            var x = System.Xml.Linq.XDocument.Parse(Xml()); var ns = x.Root.Name.Namespace;
            Register(Recorder, (string)x.Root.Element(ns + "Principals").Element(ns + "Principal").Element(ns + "UserId"), AsAdmin, on);
        }

        public static void Register(string recorder, string userSid, bool asAdmin, bool atLogon)
        {
            var xml = @"<?xml version=""1.0""?><Task version=""1.3"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
<RegistrationInfo><Description>Watches which program took the screen, opened a black window or woke the PC. Who Did That.</Description></RegistrationInfo>
<Triggers><LogonTrigger><Enabled>" + (atLogon ? "true" : "false") + "</Enabled><UserId>" + userSid + @"</UserId></LogonTrigger></Triggers>
<Principals><Principal id=""Author""><UserId>" + userSid + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>" + (asAdmin ? "HighestAvailable" : "LeastPrivilege") + @"</RunLevel></Principal></Principals>
<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>5</Priority><RestartOnFailure><Interval>PT1M</Interval><Count>3</Count></RestartOnFailure></Settings>
<Actions Context=""Author""><Exec><Command>" + SecurityElement.Escape(recorder) + "</Command></Exec></Actions></Task>";
            Root().RegisterTask(TaskName, xml, 6, null, null, 3, "D:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;FRFX;;;" + userSid + ")");
        }

        public static void Remove() { try { Root().DeleteTask(TaskName, 0); } catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException) { } }
        public static void Run() { Root().GetTask(TaskName).Run(null); }
    }
}
