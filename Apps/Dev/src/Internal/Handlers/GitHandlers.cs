namespace Markwardt.Portal.Dev;

/// <summary>Cloning with git: a product's address for it, and the viewer's access tokens.</summary>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="addresses">The readable addresses.</param>
/// <param name="tokens">The access tokens.</param>
internal sealed class GitHandlers(IGuard guard, IAccess access, IAddresses addresses, IGitTokens tokens) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetClone, CloneView>(Clone);
        rpc.Run<CreateGitToken, TextResult>((request, caller) => new() { Text = tokens.Create(caller.Require().Id, request.Name) });
        rpc.Do<RevokeGitToken>((request, caller) => tokens.Revoke(caller.Require().Id, request.TokenId));
    }

    private CloneView Clone(GetClone request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.SeeFiles, product);
        return new()
        {
            Url = $"{caller.AppUrl.TrimEnd('/')}/{addresses.Product(suite, product)}.git",
            NeedsToken = access.SourceOf(suite.Data, product) != Source.Everyone,
            Tokens = caller.Id is { } userId ? [.. tokens.Of(userId).Select(token => new GitToken { Id = token.Id, Name = token.Name, Created = token.Created })] : [],
        };
    }
}
