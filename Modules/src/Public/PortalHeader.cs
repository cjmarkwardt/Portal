namespace Markwardt.Portal.Modules;

/// <summary>
/// The optional shared header: a link to the portal, a switcher between apps, the account and signing out. Use it as a Blazor component, or take its HTML with <see cref="Render" />.
/// </summary>
public sealed class PortalHeader : ComponentBase
{
    /// <summary>Gets or sets the request, supplied by Blazor.</summary>
    [CascadingParameter]
    public HttpContext? Context { get; set; }

    /// <summary>Gets or sets the accessor used where Blazor supplies no request.</summary>
    [Inject]
    public IHttpContextAccessor? Accessor { get; set; }

    /// <summary>
    /// Builds the header for a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>Self-contained HTML, or an empty string when the request did not come through the portal.</returns>
    public static string Render(HttpContext context)
    {
        if (context.PortalIdentity is not { } identity)
        {
            return string.Empty;
        }

        HtmlEncoder encoder = HtmlEncoder.Default;
        StringBuilder html = new();
        html.Append("<header class=\"portal-header\"><style>")
            .Append(".portal-header{display:flex;gap:1rem;align-items:center;flex-wrap:wrap;padding:.5rem 1rem;background:#1f2937;color:#f9fafb;font:14px/1.4 system-ui,sans-serif}")
            .Append(".portal-header a{color:#f9fafb;text-decoration:none}.portal-header a:hover{text-decoration:underline}")
            .Append(".portal-header nav{display:flex;gap:1rem;flex:1;flex-wrap:wrap}.portal-header a[aria-current]{font-weight:700;border-bottom:2px solid currentColor}")
            .Append(".portal-header .portal-account{display:flex;gap:1rem;margin-left:auto;min-width:0;white-space:nowrap}.portal-header .portal-user{overflow:hidden;text-overflow:ellipsis}")
            .Append("@media (max-width:47.99rem){.portal-header{row-gap:0;padding:0 .75rem}.portal-header a{line-height:2.75rem;white-space:nowrap}.portal-header nav{order:1;flex:0 0 100%;flex-wrap:nowrap;overflow-x:auto;border-top:1px solid #374151}}")
            .Append("</style>");
        html.Append("<a href=\"").Append(encoder.Encode(identity.PortalUrl)).Append("\"><strong>Portal</strong></a><nav>");
        foreach (PortalAppLink app in identity.Apps)
        {
            string current = app.Url == identity.AppUrl ? " aria-current=\"page\"" : string.Empty;
            html.Append("<a href=\"").Append(encoder.Encode(app.Url)).Append('"').Append(current).Append('>').Append(encoder.Encode(app.Name)).Append("</a>");
        }

        html.Append("</nav><span class=\"portal-account\">");
        if (identity.User is { } user)
        {
            html.Append("<a class=\"portal-user\" href=\"").Append(encoder.Encode($"{identity.PortalUrl}/account")).Append("\">").Append(encoder.Encode(user.Email)).Append("</a>");
            html.Append("<a href=\"").Append(encoder.Encode($"{identity.PortalUrl}/logout")).Append("\">Sign out</a>");
        }
        else
        {
            // By way of the module's own address, so that signing in comes back to this page.
            string back = Uri.EscapeDataString($"{context.Request.PathBase}{context.Request.Path}{context.Request.QueryString}");
            html.Append("<a href=\"").Append(encoder.Encode($"{identity.AppUrl}{PortalProtocol.ReservedPath}/signin?return={back}")).Append("\">Sign in</a>");
        }

        return html.Append("</span></header>").ToString();
    }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if ((Context ?? Accessor?.HttpContext) is { } context)
        {
            builder.AddMarkupContent(0, Render(context));
        }
    }
}
