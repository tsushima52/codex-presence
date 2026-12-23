using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using LocalPresence;

internal static class UpgradeTest
{
    static int checks;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        ++checks;
    }

    static void MustFail(Action call, string name)
    {
        try { call(); }
        catch (IOException) { ++checks; return; }
        catch (InvalidDataException) { ++checks; return; }
        catch (UnauthorizedAccessException) { ++checks; return; }
        throw new Exception(name);
    }

    static int Main(string[] args)
    {
        // The only executable used by this test is a copy of the test itself.
        if (args.Length >= 2 && args[0] == Upgrade.Switch)
            return Upgrade.ConfirmStart(args[1]) ? 0 : 1;

        var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixture-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string program = Path.Combine(folder,"CodexPresence.exe");
        string staged = program + ".download";
        string previous = program + ".previous";
        string prefs = Path.Combine(folder,"settings.txt");
        string language = Path.Combine(folder,"language.txt");
        string enabled = Path.Combine(folder,"updates.txt");
        string startup = Path.Combine(folder,"Codex Presence.lnk");
        string stamp = Path.Combine(folder,"last-check.txt");
        var files = new[] {program, staged, previous, prefs, language, enabled, startup, stamp};
        try
        {
            var store = new Settings(folder);
            Check(!store.AutoUpdate,"First run requires opt-in");
            Check(store.SetAutoUpdate(true) && new Settings(folder).AutoUpdate,"Remember updates choice");
            Check(store.Save("1234567890123456789", true, true) && store.SaveLanguage(true), "Fixture choices");
            File.WriteAllText(startup, "Mock startup link");
            string[] preserved = {prefs,language,enabled,startup};
            var before = preserved.Select(File.ReadAllText).ToArray();
            store.CheckedVersion("v1.2.0");

            string self = Assembly.GetExecutingAssembly().Location;
            var bytes = File.ReadAllBytes(self);
            var incoming = new ReleaseInfo {
                Repo = UpdateFeed.Repo, Version = Upgrade.Current, Tag = "v" + Upgrade.Current.ToString(3), Size = bytes.LongLength
            };
            using (var sha = SHA256.Create())
                incoming.Digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            var installed = new Version(1,2,0,0);
            File.WriteAllText(program, "previous build");
            bool booted = false;
            Func<bool> boot = delegate { booted = true; return false; };
            File.WriteAllText(staged, "corrupt download");
            MustFail(() => Upgrade.Replace(program, staged, installed, incoming, boot), "Tampered file accepted");
            Check(!booted && File.ReadAllText(program)=="previous build", "Did not launch corrupt download");
            File.WriteAllBytes(staged,bytes);
            MustFail(() => Upgrade.Replace(program, staged, Upgrade.Current, incoming, boot), "Overwrote same version");
            MustFail(() => Upgrade.Replace(program, staged, new Version(99,0,0,0), incoming, boot), "Downgraded");
            Check(!booted, "Invalid release never starts");
            File.WriteAllText(previous, "other file");
            MustFail(() => Upgrade.Replace(program, staged, installed, incoming, boot), "Overwrote unrelated backup");
            Check(File.ReadAllText(previous) == "other file", "Keep unrelated backup");
            File.Delete(previous);
            using (var locked = File.Open(program, FileMode.Open, FileAccess.Read, FileShare.None))
                MustFail(() => Upgrade.Replace(program,staged,installed,incoming,boot),"Replaced locked file");
            Check(!Upgrade.Replace(program,staged,installed,incoming,boot) && booted &&
                  File.ReadAllText(program)=="previous build", "Roll back after failed readiness check");
            Check(File.ReadAllText(previous) == "previous build", "Preserve the backup after rollback");
            File.Delete(previous); // Synthetic previous build has no product metadata.
            File.WriteAllBytes(staged,bytes);
            MustFail(() => Upgrade.Replace(program,staged,installed,incoming,
                delegate { throw new IOException("Startup failed"); }), "Uncaught startup failure");
            Check(File.ReadAllText(program)=="previous build", "Restore previous version on exception");
            File.Delete(previous);
            Check(!Upgrade.ConfirmStart("invalid"), "Refuse invalid event ID");
            Check(!Upgrade.ConfirmStart(Guid.NewGuid().ToString("N")), "Refuse orphaned handoff");
            File.WriteAllBytes(staged,bytes);
            Check(Upgrade.Replace(program,staged,installed,incoming,delegate { return Upgrade.StartNew(program,false); }),
                "Start a real second local test process and confirm handoff");
            Check(UpdateFeed.Verify(program,incoming) && File.ReadAllText(previous)=="previous build", "Keep old build");
            Check(preserved.Select(File.ReadAllText).SequenceEqual(before), "All settings and startup remain byte-identical");
            Check(store.SetAutoUpdate(false) && !store.AutoUpdate,"Opt out");
            Console.WriteLine("PASS  {0} installation, rollback, handoff and settings checks", checks);
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex); return 1; }
        finally
        {
            foreach (var file in files)
                for (int attempt=0; File.Exists(file) && attempt<30; ++attempt)
                {
                    try { File.Delete(file); }
                    catch (IOException) { Thread.Sleep(100); }
                    catch (UnauthorizedAccessException) { Thread.Sleep(100); }
                }
            Directory.Delete(folder, false);
        }
    }
}
