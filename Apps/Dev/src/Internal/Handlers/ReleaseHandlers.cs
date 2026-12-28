namespace Markwardt.Portal.Dev;

/// <summary>Requests about releases and download tokens.</summary>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="releases">The releases.</param>
/// <param name="views">The views.</param>
/// <param name="time">The clock.</param>
/// <param name="addresses">The readable addresses.</param>
internal sealed class ReleaseHandlers(IGuard guard, IAccess access, IReleases releases, IViews views, TimeProvider time, IAddresses addresses) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<PreviewRelease, ReleasePreview>((request, caller) =>
        {
            LineRef item = guard.Line(request.LineId, caller);
            guard.Require(item.Suite, caller, PermissionKeys.ManageReleases, item.Product);
            ReleasePreview preview = releases.Preview(item.Suite, item.Line);

            // What the viewer may not see of other products is not offered or named.
            return preview with
            {
                Links = [.. preview.Links.Where(link => Sees(item.Suite, caller, link.ProductId))],
                OtherLinks = [.. preview.OtherLinks.Where(link => Sees(item.Suite, caller, link.ProductId))],
            };
        });
        rpc.Run<MakeRelease, IdResult>((request, caller) =>
        {
            LineRef item = guard.Line(request.LineId, caller);
            guard.Require(item.Suite, caller, PermissionKeys.ManageReleases, item.Product);
            guard.Active(item.Suite, item.Product);
            RequireSeen(item.Suite, caller, request.Links);
            return new() { Id = releases.Make(item.Suite, item.Line, caller.Require().Id, request.Notes, request.Links).Id };
        });
        rpc.Run<GetRelease, ReleaseView>(Page);
        rpc.Do<EditRelease>((request, caller) =>
        {
            (SuiteState suite, ProductData product, ReleaseData release) = Managed(request.ReleaseId, caller);
            if (release.IsPublished || release.JobId is null)
            {
                throw new DevException("Notes and links are edited until the release is published.");
            }

            RequireSeen(suite, caller, request.Links);
            release.Notes = request.Notes;
            release.Links = [.. release.Links.Where(link => !Sees(suite, caller, link.ProductId)), .. releases.Links(suite, product.Id, request.Links)];
        });
        rpc.Do<SetReleaseState>((request, caller) =>
        {
            (SuiteState suite, ProductData product, ReleaseData release) = Managed(request.ReleaseId, caller);
            if (request.Retired)
            {
                releases.Retire(suite, release);
            }
            else
            {
                guard.Active(suite, product);
                releases.Restore(suite, release, caller.Require().Id);
            }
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

    private bool Sees(SuiteState suite, Caller caller, string productId)
        => suite.Products.Find(productId) is { } product && access.Sees(suite.Data, caller.Id, product);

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
            Failure = Has(PermissionKeys.SeeFiles) || manages ? release.Failure : release.Failure is null ? null : "It failed.",
            Output = Has(PermissionKeys.SeeFiles) || manages ? release.Output : "",
            CanEditLinks = manages && !release.IsPublished && release.JobId is not null,
        };
    }
}
