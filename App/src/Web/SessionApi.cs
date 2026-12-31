namespace Markwardt.Portal;

/// <summary>
/// Signing in and out, choosing a password by a link, and making and confirming an account.
/// </summary>
internal sealed class SessionApi(
    IAccountService accounts,
    IJoinService joins,
    IInviteService invites,
    IInviteStore members,
    ISessionStore sessions,
    IPasskeys passkeys,
    IAppStore apps,
    ILoginThrottle throttle,
    IPortalCookies cookies,
    PortalConfig config) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/session", SignIn);
        endpoints.MapPost("/api/session/passkey", SignInWithPasskey);
        endpoints.MapPost("/api/passkey/options", (Delegate)PasskeyOptions);
        endpoints.MapDelete("/api/session", (Delegate)SignOut);
        endpoints.MapPost("/api/session/everywhere", (Delegate)SignOutEverywhere);
        endpoints.MapPost("/api/forgot", (HttpContext context, EmailRequest request) => Steady.Take(Forgot(context, request)));
        endpoints.MapGet("/api/password", ShowLink);
        endpoints.MapPost("/api/password", SetPassword);
        endpoints.MapGet("/api/confirm", ShowConfirmation);
        endpoints.MapPost("/api/confirm", Confirm);
        endpoints.MapPost("/api/signup", (HttpContext context, SignUpRequest request) => Steady.Take(SignUp(context, request)));
        endpoints.MapGet("/api/invite", CheckInvite);
        endpoints.MapPost("/api/invite/accept", Accept);
    }

    private async Task<IResult> SignIn(HttpContext context, SignInRequest request)
    {
        try
        {
            Remember(context, await accounts.SignIn(request.Email, request.Password, Address(context), context.RequestAborted));
        }
        catch (PortalException exception)
        {
            return Replies.Refused(exception.Message, StatusCodes.Status401Unauthorized);
        }

        return Replies.Done(url: LocalPath.Of(request.Return));
    }

    private async Task<PasskeyChallenge> PasskeyOptions(HttpContext context)
        => await passkeys.Challenge(context, cancellation: context.RequestAborted);

    private async Task<IResult> SignInWithPasskey(HttpContext context, PasskeySignInRequest request)
    {
        string email = "passkey";
        string address = Address(context);
        try
        {
            if (!throttle.IsAllowed($"{email}:{address}", address))
            {
                throw new PortalException("Too many failed attempts. Wait 15 minutes and try again.");
            }

            string secret = await accounts.SignInAs(await passkeys.Verify(context, request.Passkey, cancellation: context.RequestAborted), context.RequestAborted);
            Remember(context, secret);
        }
        catch (PortalException exception)
        {
            throttle.Fail($"{email}:{address}", address);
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
        string address = $"reset|{Address(context)}";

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

        User before = await accounts.UseLink(request.Token ?? string.Empty, request.Password, cancellation);

        // Someone else's link, such as one an administrator tries, leaves this browser signed in.
        if (Viewer.Of(context)?.User?.Id == before.Id)
        {
            context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        }

        // Whoever just finished their own account goes straight in, to where their invite leads.
        if (before.IsUnconfirmed)
        {
            Remember(context, await accounts.SignInAs(before.Id, cancellation));
            return Replies.Done(url: await Destination(await invites.Confirmed(before.Id, cancellation), cancellation));
        }

        return Replies.Done("Password saved. You can sign in now.");
    }

    private async Task<IResult> ShowConfirmation(HttpContext context, string token = "")
        => await accounts.FindByConfirmation(token, context.RequestAborted) is { } user
            ? Results.Json(new LinkView { Email = user.Email })
            : Replies.Refused("This link no longer works. Sign in, or sign up again.");

    private async Task<IResult> Confirm(HttpContext context, ConfirmRequest request)
    {
        CancellationToken cancellation = context.RequestAborted;
        User user = await accounts.ConfirmByLink(request.Token, request.Password, Address(context), cancellation);
        Remember(context, await accounts.SignInAs(user.Id, cancellation));
        return Replies.Done(url: await Destination(await invites.Confirmed(user.Id, cancellation), cancellation));
    }

    private async Task<IResult> SignUp(HttpContext context, SignUpRequest request)
    {
        CancellationToken cancellation = context.RequestAborted;
        Joining joining = await joins.SignUp(request.Name, request.Email, request.Password, request.Code, Address(context), cancellation);
        if (joining.User is { } user)
        {
            Remember(context, await accounts.SignInAs(user.Id, cancellation));
            return Replies.Done(url: await Destination(joining.Invite, cancellation));
        }

        return Replies.Done(joining.IsMailed
            ? "Check your mail for a link to finish. If nothing arrives, reset your password."
            : "Done. An administrator has to confirm your account before you can sign in.");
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

        return invite?.AppId is { } module
            ? Results.Json(new InviteCheck { Module = (await apps.Find(module, cancellation))?.Manifest.Name })
            : Replies.Refused("This invite link no longer works.");
    }

    private async Task<IResult> Accept(HttpContext context, TokenRequest request)
    {
        Invite invite = await invites.Accept(request.Token ?? string.Empty, Viewer.Of(context)!.User!.Id, context.RequestAborted);
        return Replies.Done(url: await Destination(invite, context.RequestAborted));
    }

    // Where an invite leads: into its module, signed in there, or to the list of modules.
    private async Task<string> Destination(Invite? invite, CancellationToken cancellation)
    {
        if (invite?.AppId is not { } module || await apps.Find(module, cancellation) is not { } app)
        {
            return "/";
        }

        return app.Manifest.Open
            ? $"{config.Url(app.Subdomain)}{PortalProtocol.ReservedPath}/signin?return={Uri.EscapeDataString(invite.ReturnPath)}"
            : $"{config.Url(app.Subdomain)}{invite.ReturnPath}";
    }

    private void Remember(HttpContext context, string secret)
        => context.Response.Cookies.Append(cookies.Session, secret, cookies.Options(sessions.CookieLifetime));

    private string Address(HttpContext context)
        => context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
}
