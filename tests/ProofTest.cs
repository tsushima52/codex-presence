using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using LocalPresence;
using Obj = System.Collections.Generic.Dictionary<string, object>;

internal static class ProofTest
{
    const string Repo = "tsushima52/codex-discord-presence";
    const string Legacy = "tsushima52/codex-presence";
    const string Tag = "v1.3.0";
    static readonly string Sha = new string('a', 40), Digest = new string('e', 64);
    static readonly string ProofName = "CodexPresence.exe " + Tag + " sha256:" + Digest;
    static int checks;

    sealed class Fixture
    {
        readonly string api;
        internal readonly string Other;
        internal bool RenameDuringProof;
        internal readonly ReleaseInfo Release = new ReleaseInfo {
            Version = new Version(1,3,0,0), Tag = Tag, Digest = Digest, Commit = Sha,
            Size = 145000, FromActions = true
        };
        internal readonly Obj Run = new Obj {
            {"id", 10000000001L}, {"run_attempt", 2}, {"head_branch", "main"}, {"head_sha", Sha},
            {"repository", new Obj {{"id",1508189720}}},
            {"head_repository", new Obj {{"id",1508189720}}},
            {"path", ".github/workflows/release.yml"}, {"event", "push"},
            {"status","completed"}, {"conclusion","success"}
        };
        internal readonly Obj Job = new Obj {
            {"id", 10000000002L}, {"run_id", 10000000001L}, {"run_attempt",2}, {"head_sha",Sha},
            {"name", ProofName}, {"head_branch","main"}, {"status","completed"}, {"conclusion","success"}
        };
        internal int Calls;

        internal Fixture(string slug)
        {
            api = "/repos/" + slug + "/actions/";
            Other = slug == Repo ? Legacy : Repo;
            Release.Repo = slug;
            ((Obj)Run["repository"])["full_name"] = slug;
            ((Obj)Run["head_repository"])["full_name"] = slug;
        }

        internal byte[] Fetch(string path, int limit, CancellationToken token)
        {
            ++Calls;
            if (!UpdateFeed.AllowedApiPath(path) || limit < 1 || limit > 4 * 1024 * 1024)
                throw new Exception("Invalid API path or limit.");
            object result;
            if (Calls == 1 && path == api + "workflows/release.yml/runs?head_sha=" + Sha +
                "&branch=main&status=success&per_page=10")
                result = new { workflow_runs = new[] { Run } };
            else if (Calls == 2 && path == api + "runs/10000000001/attempts/2/jobs?per_page=10")
                result = new { jobs = new[] { Job } };
            else throw new Exception("Unexpected API call.");
            if (Calls == 1 && RenameDuringProof) Release.Repo = Other;
            return Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(result));
        }
    }

    static void Check(string name, bool pass, int calls, Action<Fixture> edit)
    {
        foreach (string slug in new[] { Repo, Legacy })
        {
            var fixture = new Fixture(slug);
            edit(fixture);
            bool accepted = false;
            try
            {
                ReleaseProof.Require(fixture.Release, CancellationToken.None, fixture.Fetch);
                accepted = true;
            }
            catch (InvalidDataException) { }
            if (accepted != pass || calls != fixture.Calls)
                throw new Exception("Unexpected result for " + slug + ": " + name);
            ++checks;
        }
    }

    static int Main()
    {
        Check("push without any logs or artifacts", true, 2, f => { });
        Check("manual release", true, 2, f => {
            f.Run["event"] = "workflow_dispatch";
            f.Job.Remove("run_attempt");
            f.Job.Remove("head_branch");
        });
        Check("wrong uploader",false,0,f => f.Release.FromActions = false);
        Check("missing repo",false,0,f => f.Release.Repo = null);
        Check("foreign repo",false,0,f => f.Release.Repo = "elsewhere/codex-discord-presence");
        Check("repo case",false,0,f => f.Release.Repo = f.Release.Repo.ToUpperInvariant());
        Check("repo suffix",false,0,f => f.Release.Repo += "/other");
        Check("rename during proof",false,2,f => f.RenameDuringProof = true);
        Check("mixed repository name",false,1,f => ((Obj)f.Run["repository"])["full_name"] = f.Other);
        Check("mixed source name",false,1,f => ((Obj)f.Run["head_repository"])["full_name"] = f.Other);
        Check("run belongs to other slug",false,1,f => {
            ((Obj)f.Run["repository"])["full_name"] = f.Other;
            ((Obj)f.Run["head_repository"])["full_name"] = f.Other;
        });
        Check("wrong repository ID",false,1,f => ((Obj)f.Run["repository"])["id"] = 777);
        Check("wrong source ID",false,1,f => ((Obj)f.Run["head_repository"])["id"] = 777);
        Check("bad commit",false,0,f => f.Release.Commit = "main");
        Check("malformed hash",false,0,f => f.Release.Digest += " ");
        Check("tag mismatch",false,0,f => f.Release.Tag = "v1.4.0");
        Check("pull request",false,1,f => f.Run["event"] = "pull_request");
        Check("fork",false,1,f => ((Obj)f.Run["head_repository"])["full_name"] = "x/codex-presence");
        Check("different repo",false,1,f => ((Obj)f.Run["repository"])["full_name"] = "x/codex-presence");
        Check("name reused",false,1,f => {
            ((Obj)f.Run["repository"])["id"] = 777;
            ((Obj)f.Run["head_repository"])["id"] = 777;
        });
        Check("wrong workflow",false,1,f => f.Run["path"] = ".github/workflows/build.yml");
        Check("wrong branch",false,1,f => f.Run["head_branch"] = "other");
        Check("wrong commit",false,1,f => f.Run["head_sha"] = new string('c',40));
        Check("pending run",false,1,f => f.Run["status"] = "in_progress");
        Check("failed run",false,1,f => f.Run["conclusion"] = "failure");
        Check("invalid attempt",false,1,f => f.Run["run_attempt"] = 0);
        Check("failed job",false,2,f => f.Job["conclusion"] = "failure");
        Check("job skipped",false,2,f => f.Job["conclusion"] = "skipped");
        Check("wrong job branch",false,2,f => f.Job["head_branch"] = "other");
        Check("wrong job commit",false,2,f => f.Job["head_sha"] = new string('f',40));
        Check("wrong attempt",false,2,f => f.Job["run_attempt"] = 1);
        Check("wrong job run",false,2,f => f.Job["run_id"] = 5);
        Check("different digest",false,2,f => f.Release.Digest = new string('d',64));
        Check("different version",false,2,f => f.Job["name"] = ProofName.Replace(Tag, "v1.2.0"));
        Check("wrong filename",false,2,f => f.Job["name"] = ProofName.Replace("CodexPresence", "other"));
        Check("missing proof",false,2,f => f.Job["name"] = "release");
        Check("extra text",false,2,f => f.Job["name"] = ProofName + "\n");
        var cancelled = new Fixture(Repo);
        try
        {
            ReleaseProof.Require(cancelled.Release, new CancellationToken(true), cancelled.Fetch);
            throw new Exception("Ignored cancellation");
        }
        catch (OperationCanceledException) { if (cancelled.Calls != 0) throw; }
        Console.WriteLine("PASS  {0} offline GitHub Actions proof checks", checks+1);
        return 0;
    }
}
