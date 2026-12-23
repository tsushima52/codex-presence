using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using LocalPresence;

#if FEED_TEST_ONLY
[assembly: AssemblyProduct("Codex Local Presence")]
[assembly: AssemblyVersion("1.2.4.0")]
#endif

// All responses and file contents come from fixtures or this test assembly.
internal static class FeedTest
{
    const string Before = "tsushima52/codex-presence", After = "tsushima52/codex-discord-presence";
    const string Base = "https://github.com/" + Before + "/releases/";
    const string Renamed = "https://github.com/" + After + "/releases/";
    const string Bot = "{\"login\":\"github-actions[bot]\",\"id\":41898282}";
    const string Commit = "abcdef0123456789abcdef0123456789abcdef01";
    static int checks;

    static void Check(bool success, string name)
    {
        if (!success) throw new Exception("Feed test failed: " + name);
        ++checks;
    }

    static void Reject<T>(Action action, string name) where T : Exception
    {
        try { action(); }
        catch (T) { ++checks; return; }
        throw new Exception("Expected rejection: " + name);
    }

    static string Hash(byte[] bytes)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    static string Asset(string tag, string file, string sha, int size)
    {
        return "{\"name\":\"" + file + "\",\"browser_download_url\":\"" + Base + "download/" + tag + "/" + file +
            "\",\"size\":" + size.ToString(CultureInfo.InvariantCulture) + ",\"state\":\"uploaded\",\"digest\":\"sha256:" +
            sha + "\",\"uploader\":" + Bot + "}";
    }

    static string Data(string tag, byte[] bytes)
    {
        string hash = Hash(bytes);
        byte[] manifest = Encoding.ASCII.GetBytes(hash + "  CodexPresence.exe\r\n");
        return "{\"tag_name\":\"" + tag + "\",\"draft\":false,\"prerelease\":false,\"html_url\":\"" + Base +
            "tag/" + tag + "\",\"target_commitish\":\"" + Commit + "\",\"author\":" + Bot + ",\"assets\":[" +
            Asset(tag, "CodexPresence.exe", hash, bytes.Length) + "," +
            Asset(tag, "SHA256SUMS.txt", Hash(manifest), manifest.Length) + "]}";
    }

    static void Metadata()
    {
        var old = new Version(1, 2, 0, 0);
        byte[] bytes = { 3, 5, 7 };
        string data = Data("v1.2.3", bytes);
        var release = UpdateFeed.Parse(data, old);
        Check(release.Version == new Version(1, 2, 3, 0) && release.Tag == "v1.2.3" &&
            release.Size == bytes.Length && release.Digest == Hash(bytes) && release.FromActions &&
            release.Commit == Commit && release.Repo == Before, "stable metadata before rename");
        var moved = UpdateFeed.Parse(data.Replace(Base, Renamed), old);
        Check(moved.Repo == After && moved.Digest == release.Digest &&
              moved.Version == release.Version && moved.FromActions, "same release after rename");
        foreach (string unexpected in new[] { "other/codex-discord-presence", "tsushima52/codex-presence-copy",
            "tsushima52/Codex-Presence", After + "/../codex-presence", After + "%2fother", "tsushima52x/codex-presence" })
        {
            Check(!UpdateFeed.AllowedRepo(unexpected), "repository allowlist");
            Reject<InvalidDataException>(() => UpdateFeed.Parse(data.Replace(Before, unexpected), old), "wrong owner or repo");
            Check(!UpdateFeed.AllowedApiPath("/repos/" + unexpected + "/actions/runs"), "wrong repository for workflow");
        }
        Check(UpdateFeed.Parse(data, new Version(1, 2, 3)) == null &&
              UpdateFeed.Parse(data, new Version(1, 2, 3, 0)) == null &&
              UpdateFeed.Parse(data, new Version(2, 0, 0, 0)) == null, "skip current and older");
        foreach (var tag in new[] { "v1.2.3-beta", "1.2.3", "V1.2.3", "v1.2.3.0", "v1.02.3",
                                     "v1.2.65535", "v1.2.3/../test", "v1.2.3%2fother", "v1.2.3?new=1" })
            Reject<InvalidDataException>(() => UpdateFeed.Parse(Data(tag, bytes), old), "invalid tag " + tag);

        foreach (string bogus in new[] {
            "{}", "[]", data.Replace("\"draft\":false", "\"draft\":true"),
            data.Replace("\"draft\":false,", ""), data.Replace("\"prerelease\":false", "\"prerelease\":\"false\""),
            data.Replace("\"prerelease\":false", "\"prerelease\":true"),
            data.Replace(Base + "tag/", "https://github.com/other/project/releases/tag/"),
            data.Replace(Base + "tag/", Renamed + "tag/"),
            data.Replace(Base + "download/v1.2.3/SHA256SUMS.txt", Renamed + "download/v1.2.3/SHA256SUMS.txt"),
            data.Replace(Base + "download/v1.2.3/CodexPresence.exe", Renamed + "download/v1.2.3/CodexPresence.exe"),
            data.Replace(Base, "https://github.com.example.org/" + After + "/releases/"),
            data.Replace(Base, "http://github.com/" + After + "/releases/"),
            data.Replace("\"assets\":[", "\"assets\":[{},"),
            data.Replace(Base + "download/", Base + "download/other/"),
            data.Replace("download/v1.2.3/", "download/v1.2.2/"),
            data.Replace("\"uploaded\"", "\"pending\""), data.Replace("\"size\":3,", "\"size\":\"3\","),
            data.Replace("\"size\":3,", "\"size\":8388609,"), data.Replace("\"size\":3,", "\"size\":0,"),
            data.Replace("CodexPresence.exe", "codexpresence.exe"),
            data.Replace("SHA256SUMS.txt", "sums.txt"), data.Replace("sha256:", "sha1:"),
            data.Replace(Hash(bytes), "zz"), data.Replace("SHA256SUMS.txt", "CodexPresence.exe"),
            data.Replace("CodexPresence.exe", "SHA256SUMS.txt")
        }) Reject<InvalidDataException>(() => UpdateFeed.Parse(bogus, old), "invalid release");

        Check(!UpdateFeed.Parse(data.Replace("\"author\":" + Bot, "\"author\":null"), old).FromActions, "missing author");
        int where = data.LastIndexOf(Bot, StringComparison.Ordinal);
        Check(!UpdateFeed.Parse(data.Substring(0, where) + data.Substring(where).Replace("41898282", "41898281"), old)
                          .FromActions, "checksum uploader ID mismatch");
        where = data.IndexOf("\"uploader\":" + Bot, StringComparison.Ordinal);
        Check(!UpdateFeed.Parse(data.Substring(0, where) +
            data.Substring(where).Replace("github-actions[bot]", "impostor"), old).FromActions, "uploader mismatch");

        string line = release.Digest + "  CodexPresence.exe";
        UpdateFeed.ValidateSums(Encoding.ASCII.GetBytes(line + "\r\n"), release);
        UpdateFeed.ValidateSums(Encoding.ASCII.GetBytes(line + "\n"), release);
        foreach (string bad in new[] { line + "\n" + line, line + ".cmd", line.Substring(1),
                                      new string('0', 64) + "  CodexPresence.exe", line + "\n../file" })
            Reject<InvalidDataException>(() => UpdateFeed.ValidateSums(Encoding.ASCII.GetBytes(bad), release),
                                         "bad checksum manifest");
    }

    static void Policy()
    {
        const string api = "/repos/tsushima52/codex-presence/actions/";
        const string latest = "/repositories/1508189720/releases/latest";
        Check(UpdateFeed.AllowedApiPath(latest) && !UpdateFeed.AllowedApiPath(latest.Replace("1508189720", "999999"))
            && !UpdateFeed.AllowedApiPath(latest + "?redirect=yes") && !UpdateFeed.AllowedApiPath(latest + "/"),
            "latest release has one exact immutable endpoint");
        foreach (string repo in new[] { Before, After })
        {
            string path = "/repos/" + repo + "/actions/";
            Check(UpdateFeed.AllowedApiPath(path + "workflows/release.yml/runs?head_sha=" + Commit + "&branch=main&status=success&per_page=10")
                && UpdateFeed.AllowedApiPath(path + "runs/123/attempts/1/jobs?per_page=20"), "workflow endpoints");
            Check(!UpdateFeed.AllowedApiPath("/repos/" + repo + "/releases/latest"), "latest cannot use a mutable slug");
        }
        foreach (string path in new[] { "https://example.org", "/repos/other/project/actions/runs", api + "../releases",
            api + "runs/../jobs", api + "runs/%2f", api + "runs?query=@evil", api + "runs#fragment", api + "runs\\jobs" })
            Check(!UpdateFeed.AllowedApiPath(path), "invalid API path");
        const string host = "release-assets.githubusercontent.com";
        const string file = "/github-production-release-asset/1508189720/fedcba01-1234-56cd-7ef8-abcdef012345?sig=test";
        Check(UpdateFeed.AllowedRedirect(new Uri("https://" + host + file)), "release CDN");
        foreach (string address in new[] { "http://" + host + file, "https://localhost" + file,
            "https://" + host + ".example.org" + file, "https://username@" + host + file,
            "https://" + host + file.Replace("1508189720", "999999"),
            "https://" + host + "/other/.." + file, "https://" + host + file.Replace("1508189720", "123/../1508189720"),
            "https://" + host + ":8080" + file, "https://" + host + "/other/path", "https://" + host + file + "#wrong" })
            Check(!UpdateFeed.AllowedRedirect(new Uri(address)), "invalid CDN redirect");
        Check(!UpdateFeed.AllowedRedirect(null) && !UpdateFeed.AllowedRedirect(new Uri(file, UriKind.Relative)), "relative redirect");

        var current = new Version(1, 2, 3);
        foreach (string repo in new[] { Before, After })
        {
            var same = new Uri("https://github.com/" + repo + "/releases/tag/v1.2.3");
            var earlier = new Uri("/" + repo + "/releases/tag/v1.2.0", UriKind.Relative);
            Check(UpdateFeed.KnownVersion(same, current, repo) && UpdateFeed.KnownVersion(earlier, current, repo),
                "trusted redirect to same or older version");
            string other = repo == Before ? After : Before;
            Check(!UpdateFeed.KnownVersion(same, current, other) && !UpdateFeed.KnownVersion(earlier, current, other),
                "cross-repository redirect never short-circuits the pinned API");
        }
        foreach (string url in new[] { Base + "tag/v1.2.4", Base + "tag/v1.2.3?old", Base + "tag/v1.2.3-beta",
                                        "https://example.org/tag/v1.2.0", Base + "tag/v1.2.0/extra" })
            Check(!UpdateFeed.KnownVersion(new Uri(url), current, Before), "new or unknown version falls back to API");

        var token = CancellationToken.None;
        using (var stream = new MemoryStream(new byte[64]))
            Check(UpdateFeed.ReadLimited(stream, 64, token).Length == 64, "exact response limit");
        using (var stream = new MemoryStream(new byte[65]))
            Reject<InvalidDataException>(() => UpdateFeed.ReadLimited(stream, 64, token), "oversized chunked response");
        using (var stream = new MemoryStream())
            Reject<InvalidDataException>(() => UpdateFeed.ReadLimited(stream, 64, token), "empty response");
        using (var stream = new MemoryStream(new byte[64]))
            Reject<OperationCanceledException>(() => UpdateFeed.ReadLimited(stream, 64, new CancellationToken(true)),
                                              "cancel read");
    }

    static void LocalFiles()
    {
        var assembly = Assembly.GetExecutingAssembly();
        byte[] bytes = File.ReadAllBytes(assembly.Location);
        string tag = "v" + assembly.GetName().Version.ToString(3);
        var release = UpdateFeed.Parse(Data(tag, bytes), null);
        string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-feed-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "staged.download");
        Directory.CreateDirectory(folder);
        try
        {
            var token = CancellationToken.None;
            Check(UpdateFeed.Verify(assembly.Location, release), "local product version and hash");
            Check(UpdateFeed.Verify(assembly.Location, UpdateFeed.Parse(Data(tag, bytes).Replace(Base, Renamed), null)),
                  "same product after rename");
            release.Repo = "somebody/codex-discord-presence";
            Check(!UpdateFeed.Verify(assembly.Location, release), "post-parse repo tampering");
            Reject<InvalidDataException>(() => UpdateFeed.WriteNew(bytes, file, release, token), "reject untrusted staging");
            release.Repo = Before;
            var wrong = UpdateFeed.Parse(Data("v65000.4.3", bytes), null);
            Check(!UpdateFeed.Verify(assembly.Location, wrong), "correct digest but incompatible file version");
            Reject<InvalidDataException>(() => UpdateFeed.WriteNew(bytes, file, wrong, token), "wrong version rejected");
            Check(!File.Exists(file), "remove failed staging");
            byte[] arbitrary = { 65, 66, 67, 68 };
            Reject<InvalidDataException>(() => UpdateFeed.WriteNew(arbitrary, file,
                UpdateFeed.Parse(Data(tag, arbitrary), null), token), "unexpected product rejected");
            Reject<OperationCanceledException>(() => UpdateFeed.WriteNew(bytes, file, release, new CancellationToken(true)),
                                              "cancel before writing");
            Check(!File.Exists(file), "cancelled download leaves no file");
            UpdateFeed.WriteNew(bytes, file, release, token);
            Check(UpdateFeed.Verify(file, release), "new staging file verified");
            File.WriteAllBytes(file, arbitrary);
            Reject<IOException>(() => UpdateFeed.WriteNew(bytes, file, release, token), "never overwrite");
            Check(Hash(File.ReadAllBytes(file)) == Hash(arbitrary), "existing data retained");
            bytes[bytes.Length - 1] ^= 1;
            File.WriteAllBytes(file, bytes);
            Check(!UpdateFeed.Verify(file, release), "same-size tampering");
            File.Delete(file);
            Reject<InvalidDataException>(() => UpdateFeed.WriteNew(bytes, file, release, token), "digest mismatch");
            Check(!File.Exists(file), "wrong digest rejected before write");
            release.Tag = "v1.2.3/../../other";
            Check(!UpdateFeed.Verify(assembly.Location, release), "mutated release data rejected");
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
            Directory.Delete(folder, false);
        }
    }

    static int Main()
    {
        try
        {
            Metadata();
            Policy();
            LocalFiles();
            Console.WriteLine("OK update feed: {0} checks, offline", checks);
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex); return 1; }
    }
}
