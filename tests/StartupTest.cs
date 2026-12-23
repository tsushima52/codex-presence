using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using LocalPresence;

internal static class StartupTest
{
    static void Check(bool success, string label)
    {
        if (!success) throw new Exception(label);
        Console.WriteLine("OK " + label);
    }

    [STAThread]
    static int Main()
    {
        string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-startup-" + Guid.NewGuid().ToString("N"));
        string settings = Path.Combine(directory, "settings.txt");
        string shortcut = Path.Combine(directory, Startup.LinkName);
        try
        {
            Directory.CreateDirectory(directory);
            var link = new Startup(directory, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CodexPresence.exe"));
            Check(!link.Enabled && link.Set(true) && link.Enabled, "create a link in private test folder");
            Check(link.Set(true) && Directory.GetFiles(directory).Length == 1, "idempotent shortcut");
            string original = Convert.ToBase64String(File.ReadAllBytes(shortcut));
            var otherCopy = new Startup(directory, Path.Combine(directory, "CodexPresence.exe"));
            Check(!otherCopy.Enabled && !otherCopy.Set(true) && otherCopy.HasConflict,
                  "matching executable name in another folder cannot take over startup");
            Check(!otherCopy.Set(false) && otherCopy.HasConflict && link.Enabled &&
                  Convert.ToBase64String(File.ReadAllBytes(shortcut)) == original,
                  "another copy cannot remove or modify the original shortcut");
            Check(link.Set(false) && !link.Enabled && !File.Exists(shortcut), "remove shortcut");
            Check(otherCopy.Set(false) && !otherCopy.HasConflict, "reset conflict after removing the old link");
            var renamed = new Startup(directory, Path.Combine(directory, "RenamedPresence.exe"));
            Check(renamed.Set(true) && renamed.Enabled && !link.Enabled && renamed.Set(false),
                  "a renamed portable copy can manage its own shortcut");
            var store = new Settings(directory);
            bool icon, resume;
            const string id = "1234567890123456789";
            Check(store.DisableResume() && !File.Exists(settings), "no settings means no outstanding consent");
            File.WriteAllLines(settings, new [] {id, "codex_logo"});
            Check(store.Load(out icon, out resume) == id && icon && !resume, "legacy settings do not grant auto-share");
            Check(store.Save(id, false, true) && store.Load(out icon,out resume) == id && !icon && resume, "restore confirmed setting");
            using (var locked = File.Open(settings, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Check(store.Load(out icon, out resume) == "" && !resume, "unreadable settings never enable sharing");
                Check(!store.DisableResume(), "locked settings must report failure to revoke consent");
            }
            Check(store.Load(out icon, out resume) == id && resume, "a failed opt-out leaves the previous file intact");
            Check(store.DisableResume() && store.Load(out icon,out resume) == id && !resume, "keep ID when hiding");
            File.WriteAllLines(settings, new [] {"bad", "url", "resume"});
            Check(store.Load(out icon, out resume) == "" && !resume, "corrupt ID cannot resume");
            using (var open = new AutoResetEvent(false))
            {
                int probes = 0;
                bool show = Startup.WaitForCodex(open, delegate { return ++probes > 2 ? 123 : 0; }, 1);
                Check(!show && probes == 3, "wait for desktop then launch without a window");
                open.Set();
                Check(Startup.WaitForCodex(open, delegate { return 0; }, 1), "manual launch wakes a waiting instance");
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var panel = new LocalPresence.Panel("", false, false, store, link);
            app.MainWindow = panel.Window;
            panel.Start();
            bool verified = false;
            app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate
            {
                bool hidden = !panel.Window.IsVisible && !panel.Window.IsLoaded &&
                    new System.Windows.Interop.WindowInteropHelper(panel.Window).Handle == IntPtr.Zero;
                verified = hidden;
                panel.Window.Close();
            }));
            app.Run();
            Check(verified, "tray startup has no visible or pre-created main window, clean exit before first show");
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e); return 1; }
        finally
        {
            if (File.Exists(settings)) File.Delete(settings);
            if (File.Exists(shortcut)) File.Delete(shortcut);
            if (Directory.Exists(directory)) Directory.Delete(directory, false);
        }
    }
}
