using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Obj = System.Collections.Generic.Dictionary<string, object>;

namespace LocalPresence
{
    // This binds the release checksum to a successful GitHub-hosted workflow
    // record. It relies on GitHub and HTTPS, not an independent signing key.
    internal static class ReleaseProof
    {
        const long RepoId = 1508189720;
        const string Workflow = ".github/workflows/release.yml";
        const int Limit = 1024 * 1024;
        static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        static InvalidDataException Invalid()
        {
            return new InvalidDataException("Release build could not be verified.");
        }

        static object Get(Obj obj, string name)
        {
            object value;
            return obj != null && obj.TryGetValue(name, out value) ? value : null;
        }

        static long Id(Obj obj, string name)
        {
            object value = Get(obj, name);
            if (value is long) return (long)value;
            if (value is int) return (int)value;
            return -1;
        }

        static object[] Items(byte[] response, string key)
        {
            if (response == null || response.Length == 0 || response.Length > Limit) throw Invalid();
            var json = new JavaScriptSerializer { MaxJsonLength = Limit, RecursionLimit = 32 };
            var root = json.DeserializeObject(Utf8.GetString(response)) as Obj;
            var items = Get(root, key) as object[];
            if (items == null || items.Length == 0 || items.Length > 10) throw Invalid();
            return items;
        }

        static bool Succeeded(Obj item, string sha)
        {
            return Id(item, "id") > 0 && Get(item, "head_sha") as string == sha &&
                   Get(item, "status") as string == "completed" &&
                   Get(item, "conclusion") as string == "success";
        }

        static bool IsReleaseRun(Obj run, string sha, string expectedRepo)
        {
            if (!Succeeded(run, sha) || Id(run, "run_attempt") <= 0 ||
                Get(run, "path") as string != Workflow || Get(run, "head_branch") as string != "main")
                return false;
            string trigger = Get(run, "event") as string;
            if (trigger != "push" && trigger != "workflow_dispatch") return false;
            var repo = Get(run, "repository") as Obj;
            var head = Get(run, "head_repository") as Obj;
            return Get(repo, "full_name") as string == expectedRepo &&
                   Get(head, "full_name") as string == expectedRepo &&
                   Id(repo, "id") == RepoId && Id(head, "id") == RepoId;
        }

        internal static void Require(ReleaseInfo release, CancellationToken token)
        {
            Require(release, token, UpdateFeed.GetGithubJson);
        }

        // The extra overload permits offline tests with a fixture-only transport.
        internal static void Require(ReleaseInfo release, CancellationToken token,
                                     Func<string, int, CancellationToken, byte[]> fetch)
        {
            token.ThrowIfCancellationRequested();
            if (release == null || !release.FromActions || release.Version == null ||
                release.Version.Build < 0 || release.Version.Revision != 0 ||
                release.Tag != "v" + release.Version.ToString(3) ||
                !Regex.IsMatch(release.Commit ?? "", @"\A[0-9a-f]{40}\z") ||
                !Regex.IsMatch(release.Digest ?? "", @"\A[0-9a-f]{64}\z")) throw Invalid();

            // Both names are valid during the move, but a single verification must
            // stay on the name resolved by the feed, even if a rename intervenes.
            string repo = release.Repo;
            if (!UpdateFeed.AllowedRepo(repo)) throw Invalid();
            string api = "/repos/" + repo + "/actions/";
            string sha = release.Commit;
            string expected = "CodexPresence.exe " + release.Tag + " sha256:" + release.Digest;
            string path = api + "workflows/release.yml/runs?head_sha=" + sha +
                          "&branch=main&status=success&per_page=10";
            object[] runs = Items(fetch(path, Limit, token), "workflow_runs");
            token.ThrowIfCancellationRequested();
            int inspected = 0;
            foreach (object rawRun in runs)
            {
                var run = rawRun as Obj;
                if (!IsReleaseRun(run, sha, repo)) continue;
                if (++inspected > 3) break;
                long runId = Id(run, "id"), attempt = Id(run, "run_attempt");
                path = String.Format(CultureInfo.InvariantCulture, api + "runs/{0}/attempts/{1}/jobs?per_page=10",
                                     runId, attempt);
                object[] jobs = Items(fetch(path, Limit, token), "jobs");
                token.ThrowIfCancellationRequested();
                foreach (object rawJob in jobs)
                {
                    var job = rawJob as Obj;
                    if (!Succeeded(job, sha) || Id(job, "run_id") != runId ||
                        Get(job, "name") as string != expected) continue;
                    // Some API versions omit these fields. The URL pins the attempt.
                    if (job.ContainsKey("run_attempt") && Id(job, "run_attempt") != attempt) continue;
                    if (job.ContainsKey("head_branch") && Get(job, "head_branch") as string != "main") continue;
                    if (release.Repo != repo) throw Invalid();
                    return;
                }
            }
            throw Invalid();
        }
    }
}
