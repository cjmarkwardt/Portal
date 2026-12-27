namespace Markwardt.Portal;

/// <summary>
/// Hands a sign-in of the portal on to a module's host.
/// </summary>
internal sealed class AuthorizeEndpoint(IAppStore apps, IAuthorizationCodes codes, PortalConfig config) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/authorize", Authorize);

    private async Task Authorize(HttpContext context)
    {
        Viewer? viewer = Viewer.Of(context);
        IQueryCollection query = context.Request.Query;
        string state = query["state"].ToString();
        string back = Uri.EscapeDataString(LocalPath.Of(query["return"].ToString()));
        if (await apps.Find(query["app"].ToString(), context.RequestAborted) is not { } app || state.Length is 0 or > 100 || !state.All(char.IsAsciiHexDigitLower))
        {
            await Page.Message(context, StatusCodes.Status400BadRequest, "Unknown module", "There is no such module.", ("/", "Your modules"));
            return;
        }

        string callback = $"{config.Url(app.Subdomain)}{PortalProtocol.ReservedPath}/callback";

        // Only a silent request gets here without a sign-in: the module's visitor stays one.
        if (viewer is null)
        {
            context.Response.Redirect($"{callback}?anonymous=1&state={state}&return={back}");
            return;
        }

        if (!viewer.Access.CanOpen(app.Manifest))
        {
            await Page.Message(context, StatusCodes.Status403Forbidden, "No access", $"Your account has no access to {app.Manifest.Name}.", ("/", "Your modules"));
            return;
        }

        string code = codes.Issue(new AuthorizationCode(viewer.User!.Id, viewer.Session!.Id, app.Id, state));
        context.Response.Redirect($"{callback}?code={code}&return={back}");
    }
}
