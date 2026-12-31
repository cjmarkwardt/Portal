namespace Markwardt.Portal.Dev;

/// <summary>Requests about releases and download tokens.</summary>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="releases">The releases.</param>
/// <param name="deployments">Deploys releases.</param>
/// <param name="scripts">Says why a release waits.</param>
/// <param name="people">The names of users.</param>
/// <param name="views">The views.</param>
/// <param name="time">The clock.</param>
/// <param name="addresses">The readable addresses.</param>
/// <param name="store">The state.</param>
/// <param name="worker">Reads what actions files define.</param>
/// <param name="folders">Checks for room.</param>
internal sealed class ReleaseHandlers(IGuard guard, IAccess access, IReleases releases, IDeployments deployments, IReleaseScripts scripts, IPeople people, IViews views, TimeProvider time, IAddresses addresses, IStore store, IWorkerClient worker, ISuiteFolders folders) : IHandlers
{
    private readonly TimeSpan readLimit = TimeSpan.FromSeconds(10);

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<PreviewRelease, ReleasePreview>(Preview);
        rpc.Add<MakeRelease, IdResult>(Make);
        rpc.Run<GetRelease, ReleaseView>(Page);
        rpc.Do<EditRelease>((request, caller) =>
        {
            (SuiteState suite, ProductData product, ReleaseData release) = Managed(request.ReleaseId, caller);
            if (release.IsPublished || !releases.IsUnderway(release))
            {
                throw new DevException("Notes and links are edited until the release is published.");
            }

            RequireSeen(suite, caller, request.Links);
            release.Notes = request.Notes;
            release.Links = [.. release.Links.Where(link => !Sees(suite, caller, link.ProductId)), .. releases.Links(suite, product.Id, request.Links)];
        });
        rpc.Add<SetReleaseState, Done>(SetState);
        rpc.Do<ApproveDeploy>((request, caller) =>
        {
            (SuiteState suite, ProductData product, ReleaseData release) = guard.Release(request.ReleaseId, caller);
            guard.Require(suite, caller, PermissionKeys.ManageSecrets, product);
            guard.Active(suite, product, suite.Lines.Find(release.LineId));
            deployments.Approve(suite, release, caller.Require().Id, request.Hash);
        });
        rpc.Do<RunDeploy>((request, caller) =>
        {
            (SuiteState suite, ProductData product, ReleaseData release) = Managed(request.ReleaseId, caller);
            guard.Active(suite, product, suite.Lines.Find(release.LineId));
            deployments.Again(suite, release, caller.Require().Id);
        });
        rpc.Run<CreateToken, TextResult>((request, caller) =>
        {
            (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
            guard.Require(suite, caller, PermissionKeys.ManageReleases, product);
            if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 80)
            {
                throw new DevException("Say what the token is for.");
            }

            string token = Ids.Secret();
            product.Tokens.Add(new() { Id = Ids.New(), Name = request.Name.Trim(), Created = time.GetUtcNow(), Hash = Ids.Hash(token) });
            return new() { Text = token };
        });
        rpc.Do<RemoveToken>((request, caller) =>
        {
            (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
            guard.Require(suite, caller, PermissionKeys.ManageReleases, product);
            if (product.Tokens.RemoveAll(token => token.Id == request.TokenId) == 0)
            {
                throw DevException.Missing("The token");
            }
        });
    }

    private async Task<IdResult> Make(MakeRelease request, Caller caller, CancellationToken cancellation = default)
    {
        LineRef Releasing()
        {
            LineRef item = guard.Line(request.LineId, caller);
            guard.Require(item.Suite, caller, PermissionKeys.ManageReleases, item.Product);
            guard.Active(item.Suite, item.Product, item.Line);
            RequireSeen(item.Suite, caller, request.Links);
            return item;
        }

        // Permission first, so that only those who may release learn of the room.
        string suiteId = await store.Run(() => Releasing().Suite.Id, cancellation);
        await folders.CheckRoom(DataGroups.Releases, suiteId, cancellation);
        return await store.Run(
            () =>
            {
                LineRef item = Releasing();
                return new IdResult { Id = releases.Make(item.Suite, item.Line, caller.Require().Id, request.Notes, request.Links).Id };
            },
            cancellation);
    }

    private async Task<Done> SetState(SetReleaseState request, Caller caller, CancellationToken cancellation = default)
    {
        if (!request.Retired)
        {
            string suiteId = await store.Run(() => Managed(request.ReleaseId, caller).Suite.Id, cancellation);
            await folders.CheckRoom(DataGroups.Releases, suiteId, cancellation);
        }

        await store.Run(
            () =>
            {
                (SuiteState suite, ProductData product, ReleaseData release) = Managed(request.ReleaseId, caller);
                if (request.Retired)
                {
                    releases.Retire(suite, release);
                }
                else
                {
                    guard.Active(suite, product, suite.Lines.Find(release.LineId));
                    releases.Restore(suite, release, caller.Require().Id);
                }
            },
            cancellation);
        return new();
    }

    private async Task<ReleasePreview> Preview(PreviewRelease request, Caller caller, CancellationToken cancellation = default)
    {
        (ReleasePreview preview, ReadActions read) = await store.Run(
            () =>
            {
                LineRef item = guard.Line(request.LineId, caller);
                guard.Require(item.Suite, caller, PermissionKeys.ManageReleases, item.Product);
                ReleasePreview found = releases.Preview(item.Suite, item.Line);

                // What the viewer may not see of other products is not offered or named.
                return (found with
                {
                    Links = [.. found.Links.Where(link => Sees(item.Suite, caller, link.ProductId))],
                    OtherLinks = [.. found.OtherLinks.Where(link => Sees(item.Suite, caller, link.ProductId))],
                }, new ReadActions { Suite = item.Suite.Ref, Tree = new() { ProductId = item.Product.Id, LineId = item.Line.Id } });
            },
            cancellation);

        ActionsFile file;
        try
        {
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(readLimit);
            file = await worker.Send(read, limit.Token);
        }
        catch (Exception exception) when (exception is DevException or OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            // Only warnings come of it, and making the release reads the file itself.
            return preview;
        }

        List<string> warnings = [];
        if (file.Problem is { } wrong)
        {
            warnings.Add($"The release would fail on actions.json: {wrong}");
        }
        else
        {
            if (file.Check is null)
            {
                warnings.Add("There is no check action, so the release is not checked.");
            }

            if (file.Build is null)
            {
                warnings.Add("There is no build action, so the release has no files.");
            }
        }

        return preview with { Warnings = [.. warnings, .. preview.Warnings] };
    }

    private bool Sees(SuiteState suite, Caller caller, string productId)
        => suite.Products.Find(productId) is { } product && access.SeesReleases(suite.Data, caller.Id, product);

    private void RequireSeen(SuiteState suite, Caller caller, IReadOnlyList<VersionLink> links)
    {
        if (links.Any(link => !Sees(suite, caller, link.ProductId)))
        {
            throw DevException.Missing("A linked product");
        }
    }

    private ReleaseRef Managed(string releaseId, Caller caller)
    {
        ReleaseRef item = guard.Release(releaseId, caller);
        guard.Require(item.Suite, caller, PermissionKeys.ManageReleases, item.Product);
        return item;
    }

    private ReleaseView Page(GetRelease request, Caller caller)
    {
        (SuiteState suite, ProductData product, ReleaseData release) = guard.Release(request.ReleaseId, caller);
        bool Has(string key)
            => access.Has(suite.Data, caller.Id, key, product);
        if (!release.IsPublished && !Has(PermissionKeys.SeeChanges))
        {
            throw DevException.Missing("The release");
        }

        bool manages = Has(PermissionKeys.ManageReleases);
        bool sees = Has(PermissionKeys.SeeFiles) || manages;
        bool approves = Has(PermissionKeys.ManageSecrets);
        string? waiting = release.State is RunState.Waiting or RunState.Running
            ? releases.IsWaiting(suite, release) && release.Stage != ReleaseStage.Reading ? scripts.Waiting(suite, release, release.Stage is ReleaseStage.Checking or ReleaseStage.Building) : null
            : release.Deploy switch
            {
                DeployState.Waiting => scripts.Waiting(suite, release, true),
                DeployState.Fixing => scripts.Waiting(suite, release, false),
                _ => null,
            };
        string url = $"{caller.AppUrl.TrimEnd('/')}/{DevRoutes.Releases}{suite.Id}/{product.Id}/{release.Version}/files/";
        return new()
        {
            Summary = views.Release(suite, release),
            ProductName = product.Name,
            Can = access.Can(suite.Data, caller.Id, product),
            Notes = release.Notes,
            Highlights = release.Highlights,
            Changes = !Has(PermissionKeys.SeeChanges) ? [] : [.. release.ChangeIds.Select(suite.Changes.Find).OfType<ChangeData>()
                .OrderBy(change => change.Number).Select(change => new ReleasedChange { ChangeId = change.Id, Number = change.Number, Title = change.Title, Address = addresses.Change(suite, change) })],
            Files = !release.IsPublished || release.IsRetired || !Has(PermissionKeys.Download) ? []
                : [.. release.Files.Select(file => new ReleaseFile { Name = file.Name, Size = file.Size, Sha256 = file.Sha256, Url = url + Uri.EscapeDataString(file.Name) })],
            Links = [.. release.Links.Where(link => Sees(suite, caller, link.ProductId))],
            Failure = sees ? release.Failure : release.Failure is null ? null : "It failed.",
            Output = sees ? release.Output : "",
            CanEditLinks = manages && !release.IsPublished && releases.IsUnderway(release),
            Waiting = waiting,
            CanWithdraw = manages && releases.IsWaiting(suite, release),
            DeployFailure = sees ? release.DeployFailure : null,
            CanDeploy = manages && release.IsPublished && !release.IsRetired && release.Deploy is DeployState.Failed or DeployState.Held,
            CanApprove = approves && release.Deploy == DeployState.Held,
            Script = release.Deploy == DeployState.Held && (approves || sees) ? new()
            {
                Path = release.DeployScript!,
                Content = release.DeployText!,
                Hash = release.DeployHash!,

                // What the line's releases were approved with, else what was approved last, shows what changed.
                Approved = (product.Approvals.GetValueOrDefault(release.LineId) ?? product.Approvals.Values.MaxBy(approval => approval.Time))?.Content,
            } : null,
            Runs = !sees ? [] : [.. release.Runs.Select(run => new ReleaseRunInfo { Step = run.Step, User = people.Person(run.UserId, suite.Data, product), Commit = run.Commit, Time = run.Time, IsSuccess = run.IsSuccess })],
        };
    }
}
