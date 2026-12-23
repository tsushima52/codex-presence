using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;

namespace LocalPresence
{
    // Windows keeps the old process mapped to the previous image. Nothing is
    // executed from a server-supplied path. Warm up a new panel before retiring
    // the old one. The new process cannot start sharing until the old one exits.
    internal static class Upgrade
    {
        internal static readonly Version Current = Assembly.GetExecutingAssembly().GetName().Version;
        internal static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        const string Prefix = @"Local\CodexLocalPresence.Upgrade.";
        internal const string Switch = "--update-handoff";

        static bool Regular(string path)
        {
            return (File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) == 0;
        }

        static string Hash(string file)
        {
            using (var stream = File.OpenRead(file))
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(stream));
        }

        static void ValidateFolder(string file)
        {
            string root = Path.GetPathRoot(file);
            if (root.StartsWith(@"\\") || new DriveInfo(root).DriveType != DriveType.Fixed)
                throw new IOException("Automatic updates require a local disk.");
            for (var dir = new DirectoryInfo(Path.GetDirectoryName(file)); dir != null; dir = dir.Parent)
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Automatic updates require a regular folder.");
            if (!Regular(file)) throw new IOException("Invalid application location.");
        }

        internal static string Stage(ReleaseInfo item, CancellationToken token)
        {
            if (item == null || item.Version <= Current) throw new InvalidDataException();
            using (var identity = WindowsIdentity.GetCurrent())
                if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new UnauthorizedAccessException("Restart without elevation to update.");
            ValidateFolder(Exe);
            ReleaseProof.Require(item, token);
            string next = Exe + "." + Guid.NewGuid().ToString("N") + ".download";
            UpdateFeed.Download(item, next, token);
            return next;
        }

        internal static void Discard(string file)
        {
            try
            {
                if (file != null && File.Exists(file) && Regular(file)) File.Delete(file);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static bool Apply(string staged, ReleaseInfo item, bool show)
        {
            ValidateFolder(Exe);
            return Replace(Exe, staged, Current, item, delegate { return StartNew(Exe, show); });
        }

        // Separate file operations from launch so rollback can be tested offline.
        internal static bool Replace(string target, string staged, Version current,
                                     ReleaseInfo item, Func<bool> boot)
        {
            if (item == null || item.Version <= current || !Regular(target) ||
                !String.Equals(Path.GetDirectoryName(target), Path.GetDirectoryName(staged),
                              StringComparison.OrdinalIgnoreCase) || !UpdateFeed.Verify(staged, item))
                throw new InvalidDataException("Invalid update candidate.");

            string previous = target + ".previous";
            if (Directory.Exists(previous) || (File.Exists(previous) && (!Regular(previous) ||
                FileVersionInfo.GetVersionInfo(previous).ProductName != "Codex Local Presence")))
                throw new IOException("The backup path is in use.");

            string original = Hash(target);
            bool started = false;
            try
            {
                File.Replace(staged, target, previous);
                // Recheck the file under a read-only sharing lock right before launch.
                using (var protect = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    // Version resources at the running process path can still be
                    // served from the old mapped image. Verify metadata on the
                    // staged path above, then compare the actual bytes again.
                    if (protect.Length != item.Size ||
                        !String.Equals(Hash(target).Replace("-", ""), item.Digest, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Unexpected file after replacement.");
                    started = boot();
                }
                return started;
            }
            finally
            {
                if (!started && File.Exists(previous) && Regular(previous) && Hash(previous) == original)
                {
                    // The running process may still have the backup mapped.
                    // Windows can read it but cannot use it as ReplaceFile's source.
                    if (!File.Exists(target) || (Regular(target) && Hash(target) != original))
                    {
                        string recovery = target + "." + Guid.NewGuid().ToString("N") + ".download";
                        File.Copy(previous, recovery, false);
                        try
                        {
                            if (Hash(recovery) != original) throw new IOException("Backup verification failed.");
                            if (!File.Exists(target)) File.Move(recovery, target);
                            else File.Replace(recovery, target, null);
                        }
                        finally { Discard(recovery); }
                    }
                }
            }
        }

        // Events carry no IDs, credentials, paths or executable instructions.
        internal static bool StartNew(string target, bool show)
        {
            var nonce = Guid.NewGuid().ToString("N");
            using (var ready = new EventWaitHandle(false, EventResetMode.AutoReset, Prefix + nonce))
            using (var accept = new EventWaitHandle(false, EventResetMode.AutoReset, Prefix + nonce + ".accept"))
            {
                var info = new ProcessStartInfo(target, Switch + " " + nonce + (show ? "" : " --tray")) {
                    UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target)
                };
                using (var next = Process.Start(info))
                {
                    if (next == null) return false;
                    var elapsed = Stopwatch.StartNew();
                    while (elapsed.ElapsedMilliseconds < 15000 && !next.HasExited)
                    {
                        if (ready.WaitOne(120) && !next.HasExited) { accept.Set(); return true; }
                    }
                }
            }
            return false;
        }

        internal static bool ConfirmStart(string nonce)
        {
            Guid value;
            if (!Guid.TryParseExact(nonce, "N", out value)) return false;
            try
            {
                using (var ready = EventWaitHandle.OpenExisting(Prefix + nonce))
                using (var accept = EventWaitHandle.OpenExisting(Prefix + nonce + ".accept"))
                {
                    ready.Set();
                    return accept.WaitOne(18000);
                }
            }
            catch (WaitHandleCannotBeOpenedException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
