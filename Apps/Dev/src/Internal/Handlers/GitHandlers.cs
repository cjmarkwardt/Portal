namespace Markwardt.Portal.Dev;

/// <summary>A product's address for git: cloning it, the viewer's access tokens and what a browser shows there.</summary>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="addresses">The readable addresses.</param>
/// <param name="tokens">The access tokens.</param>
/// <param name="views">Shows releases.</param>
internal sealed class GitHandlers(IGuard guard, IAccess access, IAddresses addresses, IGitTokens tokens, IViews views) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetClone, CloneView>(Clone);
        rpc.Run<GetFront, FrontView>(Front);
        rpc.Run<CreateGitToken, TextResult>((request, caller) => new() { Text = tokens.Create(caller.Require().Id, request.Name) });
        rpc.Do<RevokeGitToken>((request, caller) => tokens.Revoke(caller.Require().Id, request.TokenId));
    }

    private CloneView Clone(GetClone request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.SeeFiles, product);
        return new()
        {
            Url = Url(suite, product, caller),
            NeedsToken = NeedsToken(suite, product),
            Tokens = caller.Id is { } userId ? [.. tokens.Of(userId).Select(token => new GitToken { Id = token.Id, Name = token.Name, Created = token.Created })] : [],
        };
    }

    private FrontView Front(GetFront request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        bool hasSource = access.Has(suite.Data, caller.Id, PermissionKeys.SeeFiles, product);
        bool seesReleases = access.SeesReleases(suite.Data, caller.Id, product);
        return new()
        {
            ProductId = product.Id,
            SuiteId = suite.Id,
            Name = product.Name,
            ProductAddress = addresses.Product(suite, product),
            IsRetired = product.State == LifeState.Retired || suite.Data.State == LifeState.Retired,
            HasSource = hasSource,
            CloneUrl = hasSource ? Url(suite, product, caller) : null,
            NeedsToken = hasSource && NeedsToken(suite, product),
            Lines = [.. suite.Lines.Where(line => line.ProductId == product.Id && line.State == LifeState.Active)
                .OrderByDescending(line => line.Major).ThenByDescending(line => line.Minor)
                .Select(line => new FrontLine
                {
                    Id = line.Id,
                    Branch = addresses.LineName(product, line),
                    Releases = !seesReleases ? [] : [.. suite.Releases.Peek()
                        .Where(release => release.LineId == line.Id && release.IsPublished && !release.IsRetired)
                        .OrderByDescending(release => release.Time)
                        .Select(release => views.Release(suite, release))],
                })],
        };
    }

    private string Url(SuiteState suite, ProductData product, Caller caller)
        => $"{caller.AppUrl.TrimEnd('/')}/{addresses.Product(suite, product)}.git";

    private bool NeedsToken(SuiteState suite, ProductData product)
        => access.SourceOf(suite.Data, product) != Source.Everyone;
}
