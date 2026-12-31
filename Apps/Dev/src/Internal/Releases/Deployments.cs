namespace Markwardt.Portal.Dev;

/// <summary>
/// The deploy of releases that are made: approving the script, running it and having the AI fix it; only within
/// <see cref="IStore.Run{T}" />.
/// </summary>
internal interface IDeployments
{
    /// <summary>Whether a deploy waits for something that is not running, and is to be taken on.</summary>
    /// <param name="release">The release.</param>
    /// <returns>Whether so.</returns>
    bool IsPending(ReleaseData release);

    /// <summary>Whether a deploy is under way, also while it waits for a runner but not for an approval.</summary>
    /// <param name="release">The release.</param>
    /// <returns>Whether so.</returns>
    bool IsDeploying(ReleaseData release);

    /// <summary>Starts to deploy a release, with the script as its line has it now.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    void Start(SuiteState suite, ReleaseData release);

    /// <summary>Takes a deploy on, once what it waits for is there.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    void Proceed(SuiteState suite, ReleaseData release);

    /// <summary>Takes in how the script went.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="isSuccess">Whether it succeeded.</param>
    /// <param name="error">What it said when it did not.</param>
    /// <param name="isBroken">Whether it never ran, so that there is nothing for the AI to fix.</param>
    void Ran(SuiteState suite, ReleaseData release, bool isSuccess, string error, bool isBroken);

    /// <summary>Takes in the AI's fix.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="job">The job.</param>
    /// <param name="text">What the AI said.</param>
    /// <param name="commit">The checkpoint of what it fixed.</param>
    void Fixed(SuiteState suite, ReleaseData release, JobData job, string text, string? commit);

    /// <summary>Goes back to waiting after the work on a deploy was cut off.</summary>
    /// <param name="release">The release.</param>
    void CutOff(ReleaseData release);

    /// <summary>Ends a deploy that failed.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="error">What went wrong.</param>
    void Fail(SuiteState suite, ReleaseData release, string error);

    /// <summary>Approves the script a release waits for, and deploys every release of the product that waits for it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="userId">Who approves.</param>
    /// <param name="hash">The checksum of what they read.</param>
    /// <exception cref="DevException">That is not what waits.</exception>
    void Approve(SuiteState suite, ReleaseData release, string userId, string hash);

    /// <summary>Deploys a release that is not deployed again.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="userId">Who asks.</param>
    /// <exception cref="DevException">It is not one that can be.</exception>
    void Again(SuiteState suite, ReleaseData release, string userId);

    /// <summary>Gives up the deploy of a release that goes away.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    void Drop(SuiteState suite, ReleaseData release);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="scripts">Runs the scripts.</param>
/// <param name="jobs">The jobs.</param>
/// <param name="worker">Reads the script and records fixes.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="access">The permissions.</param>
/// <param name="time">The clock.</param>
internal sealed class Deployments(IStore store, IReleaseScripts scripts, IJobs jobs, IWorkerClient worker, INotifier notifier, IAccess access, TimeProvider time) : IDeployments
{
    private readonly int fixes = 3;

    /// <inheritdoc />
    public bool IsPending(ReleaseData release)
        => release.Deploy is DeployState.Reading or DeployState.Waiting or DeployState.Fixing or DeployState.Landing;

    /// <inheritdoc />
    public bool IsDeploying(ReleaseData release)
        => IsPending(release) || release.Deploy == DeployState.Running;

    /// <inheritdoc />
    public void Start(SuiteState suite, ReleaseData release)
    {
        release.Deploy = DeployState.Reading;
        release.DeployFailure = null;
        release.Fixes = 0;
        release.Said.Clear();
        Proceed(suite, release);
    }

    /// <inheritdoc />
    public void Proceed(SuiteState suite, ReleaseData release)
    {
        if (release.JobId is not null)
        {
            return;
        }

        switch (release.Deploy)
        {
            case DeployState.Reading or DeployState.Landing:
                string suiteId = suite.Id;
                string releaseId = release.Id;
                DeployState state = release.Deploy;
                scripts.Later($"{releaseId}/deploy/{state}", cancellation => state == DeployState.Reading ? Read(suiteId, releaseId, cancellation) : Land(suiteId, releaseId, cancellation));
                break;
            case DeployState.Waiting when !IsApproved(suite, release):
                Hold(suite, release);
                break;
            case DeployState.Waiting:
                if (scripts.Start(suite, release, ReleaseStep.Deploy))
                {
                    release.Deploy = DeployState.Running;
                }

                break;
            case DeployState.Fixing:
                scripts.Fix(suite, release, Prompt(suite, release));
                break;
            default:
                break;
        }
    }

    /// <inheritdoc />
    public void Ran(SuiteState suite, ReleaseData release, bool isSuccess, string error, bool isBroken)
    {
        if (isSuccess)
        {
            release.Deploy = DeployState.Done;
            release.DeployFailure = null;
            release.Problem = null;
            scripts.DropFix(suite, release);
            Started(suite, release, "Deployed");
        }
        else if (isBroken)
        {
            Fail(suite, release, $"The runner could not run Deploy. {error}");
        }
        else
        {
            Broken(suite, release, error);
        }
    }

    /// <inheritdoc />
    public void Fixed(SuiteState suite, ReleaseData release, JobData job, string text, string? commit)
    {
        if (commit is null || commit == release.FixHead)
        {
            Fail(suite, release, $"Deploy failed and the AI altered nothing.\n{release.Problem}");
            return;
        }

        release.FixCommit = commit;
        release.FixId = job.Id;
        release.Fixes++;
        release.Said = [text];
        release.Deploy = DeployState.Landing;
        Proceed(suite, release);
    }

    /// <inheritdoc />
    public void CutOff(ReleaseData release)
    {
        if (release.Deploy == DeployState.Running)
        {
            release.Deploy = DeployState.Waiting;
        }
    }

    /// <inheritdoc />
    public void Fail(SuiteState suite, ReleaseData release, string error)
    {
        release.JobId = null;
        release.Deploy = DeployState.Failed;
        release.DeployFailure = error;
        scripts.DropFix(suite, release);
        Started(suite, release, "The deploy failed");
    }

    /// <inheritdoc />
    public void Approve(SuiteState suite, ReleaseData release, string userId, string hash)
    {
        if (release.Deploy != DeployState.Held || release.DeployHash != hash)
        {
            throw new DevException("That is not the script that waits to be approved. Read it again.");
        }

        ProductData product = suite.Products.Find(release.ProductId)!;
        product.Approvals[release.LineId] = new() { Hash = hash, Content = release.DeployText!, UserId = userId, Time = time.GetUtcNow() };
        foreach (ReleaseData held in suite.Releases.Where(other => other.ProductId == product.Id && other.Deploy == DeployState.Held && other.DeployHash == hash).ToList())
        {
            notifier.Withdraw($"release:{held.Id}", NoticeKinds.Needs);
            held.Deploy = DeployState.Waiting;
            Proceed(suite, held);
        }
    }

    /// <inheritdoc />
    public void Again(SuiteState suite, ReleaseData release, string userId)
    {
        if (!release.IsPublished || release.IsRetired || release.State is RunState.Waiting or RunState.Running || release.Deploy is not (DeployState.Failed or DeployState.Held))
        {
            throw new DevException("Only a release that is not deployed can be deployed again.");
        }

        release.RunUserId = userId;
        Start(suite, release);
    }

    /// <inheritdoc />
    public void Drop(SuiteState suite, ReleaseData release)
    {
        if (release.Deploy is DeployState.None or DeployState.Done)
        {
            return;
        }

        if (suite.Jobs.Find(release.JobId) is { } job)
        {
            jobs.Cancel(suite, job);
        }

        notifier.Withdraw($"release:{release.Id}", NoticeKinds.Needs);
        release.JobId = null;
        release.Deploy = DeployState.None;
        release.DeployFailure = null;
        scripts.DropFix(suite, release);
    }

    private bool IsApproved(SuiteState suite, ReleaseData release)
        => suite.Products.Find(release.ProductId)!.Approvals.Values.Any(approval => approval.Hash == release.DeployHash);

    private string Name(SuiteState suite, ReleaseData release)
        => $"{suite.Products.Find(release.ProductId)!.Name} {release.Version}";

    private void Hold(SuiteState suite, ReleaseData release)
    {
        release.Deploy = DeployState.Held;
        ProductData product = suite.Products.Find(release.ProductId)!;
        notifier.Tell(
            suite,
            Notice(suite, release, NoticeKinds.Needs, "The Deploy script needs approval"),
            access.Actual<IReadOnlyList<string>>(() => [.. suite.Data.Members.Keys.Where(userId => access.Has(suite.Data, userId, PermissionKeys.ManageSecrets, product))]));
    }

    // Whoever has lost their role since is told nothing of it.
    private void Started(SuiteState suite, ReleaseData release, string text)
    {
        ProductData product = suite.Products.Find(release.ProductId)!;
        notifier.Tell(
            suite,
            Notice(suite, release, NoticeKinds.Started, text),
            access.Actual<IReadOnlyList<string>>(() => access.Has(suite.Data, release.RunUserId, PermissionKeys.Report, product) ? [release.RunUserId] : []));
    }

    private PortalNotice Notice(SuiteState suite, ReleaseData release, string kind, string text)
        => new() { Kind = kind, Thing = $"release:{release.Id}", Title = Name(suite, release), Text = text, Path = $"_/releases/{release.Id}" };

    private void Broken(SuiteState suite, ReleaseData release, string error)
    {
        release.DeployFailure = error;
        if (release.Fixes >= fixes)
        {
            Fail(suite, release, error);
            return;
        }

        release.Deploy = DeployState.Fixing;
        release.Broken = ReleaseStep.Deploy;
        release.Problem = error;
        release.FixHead = release.DeployCommit;
        release.FixCommit = null;
        scripts.Print(release, "Deploy failed; the AI is to fix it.\n");
        Proceed(suite, release);
    }

    private string Prompt(SuiteState suite, ReleaseData release)
    {
        ProductData product = suite.Products.Find(release.ProductId)!;
        return $"Version {release.Version} of {product.Name} was released, and its Deploy action (see actions.json) failed. Find out why and fix its script, {release.DeployScript}, in {product.FolderName}/. "
            + "Deploy must be safe to run again, skipping what is already sent. It is a single self-contained file, with packages at fixed versions, run in a folder holding only the release's files, with secrets as environment variables. "
            + $"Someone approves it before it runs again. The end of its output:\n\n{release.Problem}";
    }

    // Null when the release no longer waits for this.
    private (SuiteState Suite, ReleaseData Release)? Current(string suiteId, string releaseId, DeployState state)
        => store.Suite(suiteId) is { } suite && suite.Releases.Find(releaseId) is { JobId: null } release && release.Deploy == state ? (suite, release) : null;

    private async Task Read(string suiteId, string releaseId, CancellationToken cancellation)
    {
        (SuiteRef Suite, string ProductId, string LineId)? asked = await store.Run<(SuiteRef, string, string)?>(
            () => Current(suiteId, releaseId, DeployState.Reading) is { } found ? (found.Suite.Ref, found.Release.ProductId, found.Release.LineId) : null,
            cancellation);
        if (asked is not { } from)
        {
            return;
        }

        string? commit = null;
        string? path = null;
        try
        {
            commit = (await worker.Send(new GetHead { Suite = from.Suite, ProductId = from.ProductId, LineId = from.LineId }, cancellation)).Text;
            TreeRef tree = new() { ProductId = from.ProductId, Commit = commit };
            ActionsFile actions = await worker.Send(new ReadActions { Suite = from.Suite, Tree = tree }, cancellation);
            if (actions.Problem is { } wrong)
            {
                await Unread($"actions.json: {wrong}");
                return;
            }

            path = actions.Deploy;
            if (path is null)
            {
                await store.Run(
                    () =>
                    {
                        if (Current(suiteId, releaseId, DeployState.Reading) is { } found)
                        {
                            Fail(found.Suite, found.Release, "The line no longer has a Deploy action.");
                        }
                    },
                    cancellation);
                return;
            }

            FileContent content = await worker.Send(new ReadTreeFile { Suite = from.Suite, Tree = tree, Path = path }, cancellation);
            if (content.IsTruncated || content.Text is not { } text)
            {
                await Unread($"{path} is too large or is not text.");
                return;
            }

            await store.Run(
                () =>
                {
                    if (Current(suiteId, releaseId, DeployState.Reading) is { } found)
                    {
                        found.Release.DeployCommit = commit;
                        found.Release.DeployScript = path;
                        found.Release.DeployText = text;
                        found.Release.DeployHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
                        found.Release.Deploy = DeployState.Waiting;
                        Proceed(found.Suite, found.Release);
                    }
                },
                cancellation);
        }
        catch (DevException exception) when (exception.Status != 503)
        {
            await Unread(exception.Message);
        }

        Task Unread(string error)
            => store.Run(
                () =>
                {
                    if (Current(suiteId, releaseId, DeployState.Reading) is { } found)
                    {
                        found.Release.DeployCommit = commit;
                        found.Release.DeployScript = path ?? found.Release.DeployScript;
                        Broken(found.Suite, found.Release, error);
                    }
                },
                cancellation);
    }

    private async Task Land(string suiteId, string releaseId, CancellationToken cancellation)
    {
        LandFix? land = await store.Run(
            () => Current(suiteId, releaseId, DeployState.Landing) is { } found
                ? new LandFix
                {
                    Suite = found.Suite.Ref,
                    ProductId = found.Release.ProductId,
                    LineId = found.Release.LineId,
                    Commit = found.Release.FixCommit!,
                    Head = found.Release.FixHead!,
                    ChangeId = found.Release.FixId!,
                }
                : null,
            cancellation);
        if (land is null)
        {
            return;
        }

        bool moved = (await worker.Send(land, cancellation)).Moved;
        await store.Run(
            () =>
            {
                if (Current(suiteId, releaseId, DeployState.Landing) is not { } found)
                {
                    return;
                }

                if (moved)
                {
                    scripts.Landed(found.Suite, found.Release);
                }
                else
                {
                    scripts.Print(found.Release, "The line moved while the script was fixed, so it is run as the line has it now.\n");
                }

                scripts.DropFix(found.Suite, found.Release);
                found.Release.Deploy = DeployState.Reading;
                Proceed(found.Suite, found.Release);
            },
            cancellation);
    }
}
