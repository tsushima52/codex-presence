using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace LocalPresence
{
    internal sealed class ReleaseInfo
    {
        internal Version Version;
        internal string Tag, Digest, Commit, Repo;
        internal long Size;
        internal bool FromActions;
    }

    internal static class UpdateFeed
    {
        internal const string Repo = "tsushima52/codex-discord-presence";
        internal const string LegacyRepo = "tsushima52/codex-presence";
        // The numeric repository ID survives a rename, even if the old name is reused.
        const string Latest = "/repositories/1508189720/releases/latest";
        const string Actions = "/repos/" + Repo + "/actions/";
        const string LegacyActions = "/repos/" + LegacyRepo + "/actions/";
        const string Executable = "CodexPresence.exe", Checksums = "SHA256SUMS.txt";
        const int MaxExe = 8 * 1024 * 1024, MaxJson = 4 * 1024 * 1024;
        static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        static InvalidDataException Invalid() { return new InvalidDataException("Invalid update data."); }

        internal static bool AllowedRepo(string repo) { return repo == Repo || repo == LegacyRepo; }

        static string Releases(string repo)
        {
            if (!AllowedRepo(repo)) throw Invalid();
            return "https://github.com/" + repo + "/releases/";
        }

        internal static ReleaseInfo Check(Version current, CancellationToken token)
        {
            if (current == null) throw new ArgumentNullException("current");
            token.ThrowIfCancellationRequested();
            if (AlreadyCurrent(current, token)) return null;
            return ReadLatest(current, token);
        }

        static Version Full(Version version)
        {
            return new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
        }

        // A public website redirect can save one API request on ordinary daily
        // checks. Never follow it or use its value to select a download.
        static bool AlreadyCurrent(Version current, CancellationToken token)
        {
            try
            {
                using (var client = Client())
                {
                    client.Timeout = TimeSpan.FromSeconds(8);
                    foreach (string repo in new[] { Repo, LegacyRepo })
                    {
                        using (var response = client.GetAsync(Releases(repo) + "latest", HttpCompletionOption.ResponseHeadersRead,
                                                              token).GetAwaiter().GetResult())
                        {
                            // Before the rename the new name is absent. A newer release,
                            // another redirect or any other error requires the pinned API.
                            if (repo == Repo && response.StatusCode == HttpStatusCode.NotFound) continue;
                            return (int)response.StatusCode == 302 &&
                                KnownVersion(response.Headers.Location, current, repo);
                        }
                    }
                    return false;
                }
            }
            catch (Exception)
            {
                token.ThrowIfCancellationRequested();
                return false;
            }
        }

        internal static bool KnownVersion(Uri location, Version current, string repo)
        {
            if (location == null || !AllowedRepo(repo)) return false;
            string prefix = location.IsAbsoluteUri ? Releases(repo) + "tag/" : "/" + repo + "/releases/tag/";
            string value = location.OriginalString;
            if (!value.StartsWith(prefix, StringComparison.Ordinal)) return false;
            try { return ParseTag(value.Substring(prefix.Length)) <= Full(current); }
            catch (InvalidDataException) { return false; }
        }

        internal static ReleaseInfo FromLatest(CancellationToken token = default(CancellationToken))
        {
            return ReadLatest(null, token);
        }

        static ReleaseInfo ReadLatest(Version current, CancellationToken token)
        {
            byte[] data = GetGithubJson(Latest, 512 * 1024, token);
            token.ThrowIfCancellationRequested();
            return Parse(Utf8.GetString(data), current);
        }

        static object Field(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj == null || !obj.TryGetValue(key, out value)) return null;
            return value;
        }

        static long Integer(object value)
        {
            if (value is int) return (int)value;
            if (value is long) return (long)value;
            return -1;
        }

        static bool Bot(object obj)
        {
            var user = obj as Dictionary<string, object>;
            return Field(user, "login") as string == "github-actions[bot]" &&
                   Integer(Field(user, "id")) == 41898282;
        }

        static Version ParseTag(string tag)
        {
            const string number = @"(?:0|[1-9][0-9]{0,4})";
            if (tag == null || !Regex.IsMatch(tag, @"\Av" + number + @"\." + number + @"\." + number + @"\z"))
                throw Invalid();
            var version = new Version(tag.Substring(1) + ".0");
            if (version.Major > 65534 || version.Minor > 65534 || version.Build > 65534) throw Invalid();
            return version;
        }

        // Download links are derived exclusively from a validated tag and constants.
        static string AssetUrl(string repo, string tag, string name)
        {
            return Releases(repo) + "download/" + tag + "/" + name;
        }

        internal static ReleaseInfo Parse(string text, Version current)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 512 * 1024, RecursionLimit = 32 };
            var item = json.DeserializeObject(text) as Dictionary<string, object>;
            string tag = Field(item, "tag_name") as string;
            Version version = ParseTag(tag);
            string html = Field(item, "html_url") as string;
            string repo = html == Releases(Repo) + "tag/" + tag ? Repo :
                html == Releases(LegacyRepo) + "tag/" + tag ? LegacyRepo : null;
            if (repo == null || !Object.Equals(Field(item, "draft"), false) ||
                !Object.Equals(Field(item, "prerelease"), false)) throw Invalid();
            if (current != null && version <= Full(current)) return null;

            var assets = Field(item, "assets") as object[];
            if (assets == null || assets.Length != 2) throw Invalid();
            string commit = Field(item, "target_commitish") as string;
            var result = new ReleaseInfo {
                Tag = tag, Version = version, Commit = commit, Repo = repo,
                FromActions = Bot(Field(item, "author"))
            };
            bool sums = false;
            foreach (var raw in assets)
            {
                var asset = raw as Dictionary<string, object>;
                string name = Field(asset, "name") as string;
                if (name != Executable && name != Checksums) throw Invalid();
                string digest = Field(asset, "digest") as string;
                long size = Integer(Field(asset, "size"));
                if (Field(asset, "state") as string != "uploaded" ||
                    Field(asset, "browser_download_url") as string != AssetUrl(repo, tag, name) ||
                    digest == null || !Regex.IsMatch(digest, @"\Asha256:[0-9a-fA-F]{64}\z") ||
                    size < 1 || size > (name == Executable ? MaxExe : 1024)) throw Invalid();
                result.FromActions &= Bot(Field(asset, "uploader"));
                if (name == Checksums)
                {
                    if (sums) throw Invalid();
                    sums = true;
                }
                else
                {
                    if (result.Digest != null) throw Invalid();
                    result.Digest = digest.Substring(7).ToLowerInvariant();
                    result.Size = size;
                }
            }
            if (!sums || result.Digest == null) throw Invalid();
            return result;
        }

        // Allow only repository-specific GitHub API calls. Do not send an API
        // token, follow repository renames, or take an absolute URL from metadata.
        internal static byte[] GetGithubJson(string apiPath, int limit, CancellationToken token)
        {
            if (limit < 1 || limit > MaxJson || !AllowedApiPath(apiPath)) throw Invalid();
            return Fetch(new Uri("https://api.github.com" + apiPath), limit, true, token);
        }

        internal static bool AllowedApiPath(string path)
        {
            if (path == Latest) return true;
            if (path == null || path.Length > 2048) return false;
            string prefix = path.StartsWith(Actions, StringComparison.Ordinal) ? Actions :
                path.StartsWith(LegacyActions, StringComparison.Ordinal) ? LegacyActions : null;
            return prefix != null && Regex.IsMatch(path.Substring(prefix.Length),
                @"\A[a-zA-Z0-9_-][a-zA-Z0-9_.-]*(?:/[a-zA-Z0-9_-][a-zA-Z0-9_.-]*)*(?:\?[a-zA-Z0-9_.=&-]+)?\z");
        }

        internal static bool AllowedRedirect(Uri uri)
        {
            return uri != null && uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps &&
                uri.Port == 443 && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
                uri.Host == "release-assets.githubusercontent.com" &&
                Regex.IsMatch(uri.OriginalString, @"\Ahttps://release-assets\.githubusercontent\.com/github-production-release-asset/1508189720/[a-zA-Z0-9_-]{1,128}(?:\?[^\s#\\]*)?\z");
        }

        static HttpClient Client()
        {
            var client = new HttpClient(new HttpClientHandler {
                AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
                SslProtocols = SslProtocols.Tls12, AutomaticDecompression = DecompressionMethods.None
            });
            client.DefaultRequestHeaders.UserAgent.ParseAdd("CodexPresence-Windows/1");
            return client;
        }

        // The deadline covers the headers, optional CDN redirect and body together.
        static byte[] Fetch(Uri uri, int limit, bool api, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var client = Client())
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(api ? 15 : 45));
                var ct = deadline.Token;
                if (api) client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                for (int step = 0; step < 2; ++step)
                {
                    using (var response = client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct)
                                                .GetAwaiter().GetResult())
                    {
                        int status = (int)response.StatusCode;
                        if (!api && step == 0 && (status == 302 || status == 303 || status == 307 || status == 308))
                        {
                            Uri next = response.Headers.Location;
                            if (!AllowedRedirect(next)) throw Invalid();
                            uri = next;
                            continue;
                        }
                        if (status != 200) throw new HttpRequestException("GitHub status " + status);
                        var headers = response.Content.Headers;
                        if (headers.ContentLength > limit || headers.ContentEncoding.Count != 0) throw Invalid();
                        // Framework HttpClient timeouts end at the headers in this mode.
                        using (ct.Register(response.Dispose))
                        using (var stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        {
                            byte[] data = ReadLimited(stream, limit, ct);
                            if (headers.ContentLength.HasValue && headers.ContentLength.Value != data.Length) throw Invalid();
                            return data;
                        }
                    }
                }
            }
            throw Invalid();
        }

        internal static byte[] ReadLimited(Stream stream, int limit, CancellationToken token)
        {
            byte[] buffer = new byte[16384];
            using (var output = new MemoryStream())
            {
                for (;;)
                {
                    token.ThrowIfCancellationRequested();
                    int count = stream.ReadAsync(buffer, 0, Math.Min(buffer.Length, limit + 1 - (int)output.Length),
                                                 token).GetAwaiter().GetResult();
                    if (count == 0) break;
                    if (output.Length + count > limit) throw Invalid();
                    output.Write(buffer, 0, count);
                }
                if (output.Length == 0) throw Invalid();
                return output.ToArray();
            }
        }

        static ReleaseInfo Checked(ReleaseInfo item)
        {
            if (item == null) throw Invalid();
            var r = new ReleaseInfo { Repo = item.Repo, Version = item.Version, Tag = item.Tag, Digest = item.Digest, Size = item.Size };
            if (!AllowedRepo(r.Repo) || ParseTag(r.Tag) != r.Version || r.Size < 1 || r.Size > MaxExe ||
                r.Digest == null || !Regex.IsMatch(r.Digest, @"\A[0-9a-fA-F]{64}\z")) throw Invalid();
            return r;
        }

        static bool Matches(Stream input, ReleaseInfo release)
        {
            if (input.Length != release.Size) return false;
            using (var sha = SHA256.Create())
                return String.Equals(BitConverter.ToString(sha.ComputeHash(input)).Replace("-", ""),
                                     release.Digest, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool Verify(string localFile, ReleaseInfo release)
        {
            try
            {
                var r = Checked(release);
                if ((File.GetAttributes(localFile) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    return false;
                using (var file = new FileStream(localFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (!Matches(file, r)) return false;
                    var info = FileVersionInfo.GetVersionInfo(localFile);
                    return info.ProductName == "Codex Local Presence" && info.FileVersion == r.Version.ToString(4)
                        && info.FileMajorPart == r.Version.Major && info.FileMinorPart == r.Version.Minor
                        && info.FileBuildPart == r.Version.Build && info.FilePrivatePart == 0;
                }
            }
            catch (Exception) { return false; }
        }

        internal static void Download(ReleaseInfo release, string newFile, CancellationToken token)
        {
            var r = Checked(release);
            token.ThrowIfCancellationRequested();
            if (File.Exists(newFile) || Directory.Exists(newFile)) throw new IOException("Destination already exists.");
            var sums = Fetch(new Uri(AssetUrl(r.Repo, r.Tag, Checksums)), 1024, false, token);
            ValidateSums(sums, r);
            byte[] data = Fetch(new Uri(AssetUrl(r.Repo, r.Tag, Executable)), (int)r.Size, false, token);
            WriteNew(data, newFile, r, token);
        }

        internal static void ValidateSums(byte[] data, ReleaseInfo r)
        {
            if (data.Length > 1024) throw Invalid();
            var match = Regex.Match(Utf8.GetString(data), @"\A([a-fA-F0-9]{64})  CodexPresence\.exe(?:\r?\n)?\z");
            if (!match.Success || !String.Equals(match.Groups[1].Value, r.Digest, StringComparison.OrdinalIgnoreCase))
                throw Invalid();
        }

        internal static void WriteNew(byte[] data, string newFile, ReleaseInfo release, CancellationToken token)
        {
            var r = Checked(release);
            token.ThrowIfCancellationRequested();
            using (var input = new MemoryStream(data, false))
                if (!Matches(input, r)) throw Invalid();
            bool created = false;
            try
            {
                using (var output = new FileStream(newFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    output.Write(data, 0, data.Length);
                    output.Flush(true);
                }
                if (!Verify(newFile, r)) throw Invalid();
                token.ThrowIfCancellationRequested();
            }
            catch
            {
                if (created) File.Delete(newFile);
                throw;
            }
        }
    }
}
