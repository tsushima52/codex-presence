using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace LocalPresence
{
    // The Windows Startup folder is per user. No service, scheduled task or
    // changes to the Store package are required. The same EXE waits for Codex.
    internal sealed class Startup
    {
        internal const string Argument = "--watch";
        internal const string LinkName = "Codex Presence.lnk";
        // Keep new shortcut metadata readable on any Windows system code page.
        internal const string Description = "Codex Presence - Start in the tray with Codex";
        const string LegacyDescription = "Codex Presence · Запуск в трее вместе с Codex";
        readonly string file, program;
        // After a failed Set, distinguish a conflicting shortcut from a write error.
        internal bool HasConflict { get; private set; }

        internal Startup() : this(Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            Assembly.GetExecutingAssembly().Location) { }
        internal Startup(string folder, string exe)
        {
            if (String.IsNullOrEmpty(folder)) return;
            file = Path.Combine(folder, LinkName);
            program = Path.GetFullPath(exe);
        }

        // Do not change a shortcut with the same name created by another program.
        bool Shortcut(bool create)
        {
            object shell = null, shortcut = null;
            string path = create ? Path.Combine(Path.GetDirectoryName(file),
                Guid.NewGuid().ToString("N") + ".lnk") : file;
            try
            {
                if (file == null || (!create && !File.Exists(file))) return false;
                if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return false;
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
                shortcut = ((dynamic)shell).CreateShortcut(path);
                dynamic link = shortcut;
                if (create)
                {
                    if (File.Exists(file)) return false;
                    link.TargetPath = program;
                    link.Arguments = Argument;
                    link.WorkingDirectory = Path.GetDirectoryName(program);
                    link.Description = Description;
                    link.IconLocation = program + ",0";
                    link.Save();
                    // File.Move refuses to overwrite a link created during Save.
                    File.Move(path, file);
                    return true;
                }
                string target = (string)link.TargetPath;
                string description = (string)link.Description;
                return (string)link.Arguments == Argument && (description == Description || description == LegacyDescription) &&
                    Path.IsPathRooted(target) &&
                    String.Equals(Path.GetFullPath(target), program, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                if (shortcut != null) Marshal.FinalReleaseComObject(shortcut);
                if (shell != null) Marshal.FinalReleaseComObject(shell);
                if (create && File.Exists(path)) File.Delete(path);
            }
        }

        internal bool Enabled
        {
            get { try { return Shortcut(false); } catch (Exception) { return false; } }
        }
        internal bool Set(bool enable)
        {
            HasConflict = false;
            try
            {
                if (file == null) return false;
                FileAttributes attributes;
                try { attributes = File.GetAttributes(file); }
                catch (FileNotFoundException) { return !enable || (Shortcut(true) && Enabled); }
                catch (DirectoryNotFoundException) { return !enable; }
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 || !Enabled)
                {
                    HasConflict = true;
                    return false;
                }
                if (enable) return true;
                File.Delete(file);
                return !File.Exists(file);
            }
            catch (Exception) { return false; }
        }

        // No WPF window, tray icon, log access or Discord client while waiting.
        // A manual launch can still request the settings window at any time.
        internal static bool WaitForCodex(WaitHandle open, Func<long> started, int interval)
        {
            for (;;)
            {
                if (open.WaitOne(0)) return true;
                try { if (started() > 0) return false; }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }
                if (open.WaitOne(interval)) return true;
            }
        }
    }
}
