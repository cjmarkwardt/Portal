namespace Markwardt.Portal;

/// <summary>
/// Signing in and out, choosing a password by a link, and making an account.
/// </summary>
internal sealed class SessionApi(
    IAccountService accounts,
    IJoinService joins,
    IInviteService invites,
    IInviteStore members,
    IMailService mail,
    ISessionStore sessions,
    IAppStore apps,
    ILoginThrottle throttle,
    IPortalCookies cookies,
    PortalConfig config) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/session", SignIn);
        endpoints.MapDelete("/api/session", (Delegate)SignOut);
        endpoints.MapPost("/api/session/everywhere", (Delegate)SignOutEverywhere);
        endpoints.MapPost("/api/forgot", Forgot);
        endpoints.MapGet("/api/password", ShowLink);
        endpoints.MapPost("/api/password", SetPassword);
        endpoints.MapPost("/api/signup", SignUp);
        endpoints.MapGet("/api/invite", CheckInvite);
        endpoints.MapPost("/api/invite/signup", SignUpByInvite);
        endpoints.MapPost("/api/invite/accept", Accept);
    }

    private async Task<IResult> SignIn(HttpContext context, SignInRequest request)
    {
        try
        {
            await Enter(context, request.Email, request.Password);
        }
        catch (PortalException exception)
        {
            return Replies.Refused(exception.Message, StatusCodes.Status401Unauthorized);
        }

        return Replies.Done(url: LocalPath.Of(request.Return));
    }

    private async Task<IResult> SignOut(HttpContext context)
    {
        if (Viewer.Of(context)?.Session is { } session)
        {
            await accounts.SignOut(session, context.RequestAborted);
        }

        context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        return Replies.Done(url: "/login");
    }

    private async Task<IResult> SignOutEverywhere(HttpContext context)
    {
        await accounts.SignOutEverywhere(Viewer.Of(context)!.User!.Id, context.RequestAborted);
        context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        return Replies.Done(url: "/login");
    }

    private async Task<IResult> Forgot(HttpContext context, EmailRequest request)
    {
        string email = request.Email.Trim();
        string address = $"reset:{Address(context)}";

        // Each request can send a message, so they are limited like failed sign-ins, and the answer is always the same.
        if (email.Length <= 254 && throttle.IsAllowed($"reset:{email}", address))
        {
            throttle.Fail($"reset:{email}", address);
            await accounts.RequestReset(email, context.RequestAborted);
        }

        return Replies.Done("If the account allows it, a reset link is on its way. Administrators cannot reset by email.");
    }

    private async Task<IResult> ShowLink(HttpContext context, string token = "")
        => await accounts.FindByLink(token, context.RequestAborted) is { } user
            ? Results.Json(new LinkView { Email = user.Email })
            : Replies.Refused("This link no longer works. Ask for a new one.");

    private async Task<IResult> SetPassword(HttpContext context, NewPasswordRequest request)
    {
        CancellationToken cancellation = context.RequestAborted;
        if (request.Password != request.Again)
        {
            throw new PortalException("The two passwords differ.");
        }

        User? owner = await accounts.FindByLink(request.Token ?? string.Empty, cancellation);
        User user = await accounts.UseLink(request.Token ?? string.Empty, request.Password, cancellation);

        // Someone else's link, such as an invitation an administrator tries, leaves this browser signed in.
        if (Viewer.Of(context)?.User?.Id == user.Id)
        {
            context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        }

        if (user.IsPending)
        {
            return Replies.Done("Password saved. Your account is waiting for approval.");
        }

        // Whoever just made their own account goes straight in, to where their invite leads.
        if (owner is { IsUnconfirmed: true })
        {
            await Enter(context, user.Email, request.Password);
            return Replies.Done(url: await members.Last(user.Id, cancellation) is { } invite ? await Destination(invite, cancellation) : "/");
        }

        return Replies.Done("Password saved. You can sign in now.");
    }

    private async Task<IResult> SignUp(HttpContext context, SignUpRequest request)
    {
        await joins.SignUp(request.Name, request.Email, Address(context), context.RequestAborted);
        return Replies.Done("Check your mail for a link to finish.");
    }

    private async Task<IResult> CheckInvite(HttpContext context, string code = "")
    {
        CancellationToken cancellation = context.RequestAborted;
        Viewer? viewer = Viewer.Of(context);
        Invite? invite = await invites.Find(code, cancellation);

        // One who joined by a link may follow it again after its uses are gone.
        if (invite is null && viewer?.User is { } user && await members.Find(code, cancellation) is { } old && await members.Has(old.Id, user.Id, cancellation))
        {
            invite = old;
        }

        if (invite is null)
        {
            return Replies.Refused("This invite link no longer works.");
        }

        return Results.Json(new InviteCheck
        {
            Module = invite.AppId is null ? null : (await apps.Find(invite.AppId, cancellation))?.Manifest.Name,
            AllowsSignUp = invite.AllowsSignUp,
            NeedsApproval = invite.NeedsApproval,
            AsksPassword = await mail.Settings(cancellation) is null,
        });
    }

    private async Task<IResult> SignUpByInvite(HttpContext context, SignUpRequest request)
    {
        CancellationToken cancellation = context.RequestAborted;
        Joining joining = await joins.SignUpByInvite(request.Code ?? string.Empty, request.Name, request.Email, request.Password, Address(context), cancellation);
        if (joining.IsMailed)
        {
            return Replies.Done("Check your mail for a link to finish.");
        }

        if (joining.User!.IsPending)
        {
            return Replies.Done("Account made. It is waiting for approval.");
        }

        await Enter(context, joining.User.Email, request.Password!);
        return Replies.Done(url: await Destination(joining.Invite, cancellation));
    }

    private async Task<IResult> Accept(HttpContext context, TokenRequest request)
    {
        Invite invite = await invites.Accept(request.Token ?? string.Empty, Viewer.Of(context)!.User!.Id, context.RequestAborted);
        return Replies.Done(url: await Destination(invite, context.RequestAborted));
    }

    // Where an invite leads: into its module, signed in there, or to the list of modules.
    private async Task<string> Destination(Invite invite, CancellationToken cancellation)
    {
        if (invite.AppId is null || await apps.Find(invite.AppId, cancellation) is not { } app)
        {
            return "/";
        }

        return app.Manifest.Open
            ? $"{config.Url(app.Subdomain)}{PortalProtocol.ReservedPath}/signin?return={Uri.EscapeDataString(invite.ReturnPath)}"
            : $"{config.Url(app.Subdomain)}{invite.ReturnPath}";
    }

    private async Task Enter(HttpContext context, string email, string password)
    {
        string secret = await accounts.SignIn(email, password, Address(context), context.RequestAborted);
        context.Response.Cookies.Append(cookies.Session, secret, cookies.Options(sessions.CookieLifetime));
    }

    private string Address(HttpContext context)
        => context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
}
