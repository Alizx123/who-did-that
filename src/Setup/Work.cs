using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace WhoDidThat.Setup
{
    class Options
    {
        public bool Admin = true, Autostart = true, Desktop;
        /// <summary>An update keeps what was chosen before.</summary>
        public static Options Current()
        {
            var o = new Options();
            if (Work.InstalledVersion != null && Startup.HasTask) { o.Admin = Startup.AsAdmin; o.Autostart = Work.TaskAtLogon(); o.Desktop = File.Exists(Work.DesktopLink); }
            return o;
        }
    }

    /// <summary>Puts the program in place, or takes it away. If a step fails, the version that was there before is put back.</summary>
    static class Work
    {
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WhoDidThat";
        public static readonly string Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Who Did That");
        static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "WhoDidThat");
        static readonly string MenuLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Who Did That.lnk");
        public static readonly string DesktopLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Who Did That.lnk");
        static readonly string WindowsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        static readonly SecurityIdentifier Admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), System_ = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), Users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        public static bool HasPayload { get { return Assembly.GetExecutingAssembly().GetManifestResourceInfo("payload.zip") != null; } }
        public static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }
        public static string InstalledVersion { get { using (var k = Registry.LocalMachine.OpenSubKey(UninstallKey)) return k == null ? null : k.GetValue("DisplayVersion") as string; } }
        public static bool TaskAtLogon()
        {
            try { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect(); return !Regex.IsMatch((string)s.GetFolder("\\").GetTask(Startup.TaskName).Xml, @"<LogonTrigger>\s*<Enabled>false<"); }
            catch (Exception) { return true; }
        }

        // ---- install

        public static void Install(Options o, Action<double> progress, CancellationToken stop)
        {
            var user = PersonAtTheScreen(); string fresh = Target + ".new", old = Target + ".old";
            if (new DriveInfo(Target.Substring(0, 1)).AvailableFreeSpace < 600L << 20) throw new IOException("Not enough free space on the disk (600 MB needed).");
            Delete(fresh);
            try { Unpack(fresh, p => progress(p * .8), stop); stop.ThrowIfCancellationRequested(); }
            catch { Delete(fresh); throw; }

            StopRunning(); progress(.86);
            Delete(old); bool had = Directory.Exists(Target), moved = false;
            try
            {
                if (had) { Retry(() => Directory.Move(Target, old)); moved = true; }
                Retry(() => Directory.Move(fresh, Target)); progress(.9);
                PrepareData(user, o.Admin);
                Startup.Register(Path.Combine(Target, "WhoDidThatRecorder.exe"), user.Value, o.Admin, o.Autostart);
                Link(MenuLink); if (o.Desktop) Link(DesktopLink); else File.Delete(DesktopLink);
                Entry(); RemoveRunKey(user); progress(.96);
            }
            catch
            {
                if (moved) { Delete(Target); Directory.Move(old, Target); } else if (!had) { Delete(Target); Startup.Remove(); File.Delete(MenuLink); }
                Delete(fresh); if (had) try { Startup.Run(); } catch (Exception) { }
                throw;
            }
            try { Delete(old); } catch (IOException) { } // a file still in use: the next update clears it
            Startup.Run(); progress(1);
        }

        static void Unpack(string to, Action<double> progress, CancellationToken stop)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            using (var zip = new ZipArchive(s))
            {
                long all = zip.Entries.Sum(e => e.Length), done = 0; var root = to + "\\"; var buffer = new byte[1 << 17];
                foreach (var e in zip.Entries.Where(e => e.Name.Length > 0))
                {
                    var file = Path.GetFullPath(Path.Combine(to, e.FullName)); if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Bad package.");
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using (var i = e.Open()) using (var f = File.Create(file)) for (int n; (n = i.Read(buffer, 0, buffer.Length)) > 0;) { stop.ThrowIfCancellationRequested(); f.Write(buffer, 0, n); done += n; progress((double)done / all); }
                }
            }
        }

        /// <summary>
        /// With an admin recorder only admins may write the history. A folder from before could have been made by anybody,
        /// so a new one is made and just the history file is brought over.
        /// </summary>
        static void PrepareData(SecurityIdentifier user, bool admin)
        {
            string before = null, history = Path.Combine(Data, "history.db");
            if (Directory.Exists(Data)) { before = Data + ".old-" + DateTime.Now.Ticks; Retry(() => Directory.Move(Data, before)); }
            var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false); acl.SetOwner(Admins);
            void Allow(IdentityReference who, FileSystemRights what) { acl.AddAccessRule(new FileSystemAccessRule(who, what, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); }
            Allow(Admins, FileSystemRights.FullControl); Allow(System_, FileSystemRights.FullControl); Allow(Users, FileSystemRights.ReadAndExecute); if (!admin) Allow(user, FileSystemRights.Modify);
            Directory.CreateDirectory(Data, acl);
            if (before == null) return;
            try
            {
                var from = Path.Combine(before, "history.db"); bool Plain(string p) { return (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0; }
                if (Plain(before) && File.Exists(from) && Plain(from)) File.WriteAllBytes(history, File.ReadAllBytes(from));
            }
            finally { Forget(before); }
        }

        /// <summary>Removes only our own files there, and never follows a link.</summary>
        static void Forget(string folder)
        {
            if (!Directory.Exists(folder)) return;
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) { Directory.Delete(folder); return; }
            foreach (var n in new[] { "history.db", "history.db-journal", "settings.json", "settings.json.new" }) { var f = Path.Combine(folder, n); if (File.Exists(f)) File.Delete(f); }
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }

        static void Entry()
        {
            using (var k = Registry.LocalMachine.CreateSubKey(UninstallKey))
            {
                var un = Path.Combine(Target, "uninstall.exe");
                k.SetValue("DisplayName", "Who Did That"); k.SetValue("DisplayVersion", Version); k.SetValue("Publisher", "Alizx123"); k.SetValue("DisplayIcon", Path.Combine(Target, "WhoDidThat.exe"));
                k.SetValue("InstallLocation", Target); k.SetValue("UninstallString", "\"" + un + "\""); k.SetValue("QuietUninstallString", "\"" + un + "\" /silent"); k.SetValue("URLInfoAbout", "https://github.com/Alizx123/who-did-that");
                k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1); k.SetValue("EstimatedSize", (int)(new DirectoryInfo(Target).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) >> 10));
            }
        }

        static void Link(string file)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = shell.CreateShortcut(file);
            l.TargetPath = Path.Combine(Target, "WhoDidThat.exe"); l.WorkingDirectory = Target; l.Description = "مين عمل كده؟"; l.Save();
        }

        /// <summary>From explorer, so the window gets the user's normal rights and not the installer's.</summary>
        public static void OpenApp() { using (Process.Start(Path.Combine(WindowsFolder, "explorer.exe"), "\"" + Path.Combine(Target, "WhoDidThat.exe") + "\"")) { } }

        // ---- remove

        /// <summary>How many things the user changed with the program and has not put back.</summary>
        public static int ChangesLeft()
        {
            try { var t = File.ReadAllText(Path.Combine(UserData(PersonAtTheScreen()), "settings.json")); return CountLeft(t); }
            catch (Exception) { return 0; }
        }

        /// <summary>Stopped tasks (0) and devices (2) that were not put back. Closed (1) and ignored (3) programs need no undoing.</summary>
        public static int CountLeft(string settings) { return Regex.Matches(settings, @"\{[^{}]*\}").Cast<Match>().Count(m => Regex.IsMatch(m.Value, "\"Kind\"\\s*:\\s*[02]\\b") && Regex.IsMatch(m.Value, "\"Undone\"\\s*:\\s*null")); }

        public static void Uninstall(bool history, Action<double> progress)
        {
            var user = PersonAtTheScreen();
            Startup.Remove(); StopRunning(); progress(.4);
            foreach (var l in new[] { MenuLink, DesktopLink }) File.Delete(l);
            RemoveRunKey(user);
            if (history) { Forget(Data); Forget(UserData(user)); }
            progress(.6);
            // This file is running, so it and its folder go last.
            foreach (var f in new DirectoryInfo(Target).EnumerateFileSystemInfos().Where(f => !f.Name.Equals("uninstall.exe", StringComparison.OrdinalIgnoreCase)).ToList())
                Retry(() => { if (f is DirectoryInfo d) d.Delete(true); else f.Delete(); });
            Delete(Target + ".old"); Delete(Target + ".new");
            Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false); progress(1);
        }

        public static void RemoveSelf()
        {
            var me = Assembly.GetExecutingAssembly().Location;
            if (!string.Equals(Path.GetDirectoryName(me), Target, StringComparison.OrdinalIgnoreCase)) return;
            using (Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c ping -n 3 127.0.0.1 >nul & del /q \"" + me + "\" & rmdir \"" + Target + "\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory })) { }
        }

        // ---- small things

        /// <summary>Asks both programs to close, wherever they run from. Force is only used on our own installed files.</summary>
        static void StopRunning()
        {
            string name; using (var h = SHA256.Create()) name = "WhoDidThat-" + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(Data.ToLowerInvariant()))).Replace("-", "").Substring(0, 16);
            EventWaitHandle e; if (EventWaitHandle.TryOpenExisting(name + "-stop", EventWaitHandleRights.Modify, out e)) using (e) e.Set();
            foreach (var p in Process.GetProcessesByName("WhoDidThat")) using (p) p.CloseMainWindow();
            var end = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < end && Process.GetProcessesByName("WhoDidThat").Concat(Process.GetProcessesByName("WhoDidThatRecorder")).Any()) Thread.Sleep(150);
            foreach (var p in Process.GetProcessesByName("WhoDidThat").Concat(Process.GetProcessesByName("WhoDidThatRecorder")))
                using (p) try { if (p.MainModule.FileName.StartsWith(Target + "\\", StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); } } catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { }
        }

        static void RemoveRunKey(SecurityIdentifier user) { using (var k = Registry.Users.OpenSubKey(user.Value + @"\Software\Microsoft\Windows\CurrentVersion\Run", true)) if (k != null) k.DeleteValue("WhoDidThat", false); }
        static string UserData(SecurityIdentifier user) { using (var k = Registry.Users.OpenSubKey(user.Value + @"\Volatile Environment")) return Path.Combine((string)k.GetValue("LOCALAPPDATA"), "WhoDidThat"); }

        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)] static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int what, out IntPtr text, out int bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
        /// <summary>The user who is signed in here. Not always the one who typed the admin password.</summary>
        static SecurityIdentifier PersonAtTheScreen()
        {
            string Ask(int what) { IntPtr p; int n; if (!WTSQuerySessionInformationW(IntPtr.Zero, Process.GetCurrentProcess().SessionId, what, out p, out n)) return ""; try { return Marshal.PtrToStringUni(p); } finally { WTSFreeMemory(p); } }
            var user = Ask(5); if (string.IsNullOrEmpty(user)) return WindowsIdentity.GetCurrent().User;
            return (SecurityIdentifier)new NTAccount(Ask(7), user).Translate(typeof(SecurityIdentifier));
        }

        static void Delete(string folder) { if (Directory.Exists(folder)) Retry(() => Directory.Delete(folder, true)); }
        static void Retry(Action a) { for (int i = 0; ; i++) try { a(); return; } catch (Exception ex) when (i < 20 && (ex is IOException || ex is UnauthorizedAccessException)) { Thread.Sleep(250); } }
        public static void Log(Exception ex) { try { File.WriteAllText(Path.Combine(WindowsFolder, "Temp", "WhoDidThat-Setup.log"), DateTime.Now + "\r\n" + ex); } catch (Exception) { } }
    }
}
