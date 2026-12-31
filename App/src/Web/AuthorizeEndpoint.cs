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
            await Page.Message(context, StatusCodes.Status400BadRequest, "Unknown Module", "There is no such module.", ("/", "Modules"));
            return;
        }

        // Back to where the module was asked from, which may be an address it had before.
        string asked = query["host"].ToString();
        string subdomain = asked.Length > 0 && (await apps.FindBySubdomain(asked, context.RequestAborted))?.Id == app.Id ? asked : app.Subdomain;
        string callback = $"{config.Url(subdomain)}{PortalProtocol.ReservedPath}/callback";

        // Only a silent request gets here without a sign-in: the module's visitor stays one.
        if (viewer is null)
        {
            context.Response.Redirect($"{callback}?anonymous=1&state={state}&return={back}");
            return;
        }

        if (!viewer.Access.CanOpen(app.Manifest))
        {
            await Page.Message(context, StatusCodes.Status403Forbidden, "No Access", $"Your account has no access to {app.Manifest.Name}.", ("/", "Modules"));
            return;
        }

        string code = codes.Issue(new AuthorizationCode(viewer.User!.Id, viewer.Session!.Id, app.Id, state));
        context.Response.Redirect($"{callback}?code={code}&return={back}");
    }
}
