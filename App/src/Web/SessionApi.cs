namespace Markwardt.Portal;

/// <summary>
/// Logging in and out, registering, choosing a password one forgot, and the links that set a password or invite.
/// </summary>
internal sealed class SessionApi(
    IAccountService accounts,
    IJoinService joins,
    IInviteService invites,
    IInviteStore members,
    ISessionStore sessions,
    IPasskeys passkeys,
    IAppStore apps,
    ICodes codes,
    ILoginThrottle throttle,
    IPortalCookies cookies,
    IAdminNotices admins,
    PortalConfig config) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/_portal/session", SignIn);
        endpoints.MapPost("/_portal/session/passkey", SignInWithPasskey);
        endpoints.MapPost("/_portal/passkey/options", (Delegate)PasskeyOptions);
        endpoints.MapDelete("/_portal/session", (Delegate)SignOut);
        endpoints.MapPost("/_portal/session/everywhere", (Delegate)SignOutEverywhere);
        endpoints.MapPost("/_portal/forgot", (HttpContext context, EmailRequest request) => Steady.Take(Forgot(context, request)));
        endpoints.MapPost("/_portal/forgot/code", Reset);
        endpoints.MapGet("/_portal/password", ShowLink);
        endpoints.MapPost("/_portal/password", SetPassword);
        endpoints.MapPost("/_portal/signup", (HttpContext context, SignUpRequest request) => Steady.Take(SignUp(context, request)));
        endpoints.MapPost("/_portal/signup/code", Confirm);
        endpoints.MapGet("/_portal/invite", CheckInvite);
        endpoints.MapPost("/_portal/invite/accept", Accept);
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

        return Replies.Done();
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

        return Replies.Done();
    }

    private async Task<IResult> SignOut(HttpContext context)
    {
        if (Viewer.Of(context)?.Session is { } session)
        {
            await accounts.SignOut(session, context.RequestAborted);
        }

        context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        return Replies.Done();
    }

    private async Task<IResult> SignOutEverywhere(HttpContext context)
    {
        await accounts.SignOutEverywhere(Viewer.Of(context)!.User!.Id, context.RequestAborted);
        context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        return Replies.Done();
    }

    // The same answer whether or not the address has an account, the cookie for the code included.
    private async Task<IResult> Forgot(HttpContext context, EmailRequest request)
    {
        string secret = await accounts.RequestReset(request.Email, Address(context), Previous(context, CodePurpose.Password), context.RequestAborted);
        Keep(context, CodePurpose.Password, secret);
        return Replies.Done("If the account allows it, we mailed a code. Administrators cannot reset by email.", code: true);
    }

    private async Task<IResult> Reset(HttpContext context, ResetRequest request)
    {
        CancellationToken cancellation = context.RequestAborted;
        if (request.Password != request.Again)
        {
            throw new PortalException("The two passwords differ.");
        }

        User before = await accounts.ResetPassword(Previous(context, CodePurpose.Password), request.Code, request.Password, Address(context), cancellation);
        context.Response.Cookies.Delete(cookies.Code(CodePurpose.Password), cookies.CodeOptions());
        return await Recovered(context, before, cancellation);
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

        return await Recovered(context, await accounts.UseLink(request.Token ?? string.Empty, request.Password, cancellation), cancellation);
    }

    private async Task<IResult> Recovered(HttpContext context, User before, CancellationToken cancellation)
    {
        // Someone else's link, such as one an administrator tries, leaves this browser logged in.
        if (Viewer.Of(context)?.User?.Id == before.Id)
        {
            context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        }

        // Whoever just finished their own account goes straight in, to where their invite leads.
        if (before.IsUnconfirmed)
        {
            Remember(context, await accounts.SignInAs(before.Id, cancellation));
            return Replies.Done("Password saved.", url: await Destination(await invites.Confirmed(before.Id, cancellation), cancellation));
        }

        return Replies.Done("Password saved. You can log in now.");
    }

    private async Task<IResult> SignUp(HttpContext context, SignUpRequest request)
    {
        CancellationToken cancellation = context.RequestAborted;
        Joining joining = await joins.SignUp(request.Name, request.Email, request.Password, request.Invite, Address(context), Previous(context, CodePurpose.Register), cancellation);
        if (joining.User is { } user)
        {
            Remember(context, await accounts.SignInAs(user.Id, cancellation));
            return Replies.Done(url: await Destination(joining.Invite, cancellation));
        }

        if (joining.Secret is { } secret)
        {
            Keep(context, CodePurpose.Register, secret);
            return Replies.Done("Enter the code we mailed you. If none arrives, reset your password.", code: true);
        }

        if (joining.Waiting is { } waiting)
        {
            await admins.AccountWaits(waiting, cancellation);
        }

        return Replies.Done("Done. An administrator has to confirm your account before you can log in.");
    }

    private async Task<IResult> Confirm(HttpContext context, CodeRequest request)
    {
        CancellationToken cancellation = context.RequestAborted;
        User user = await accounts.ConfirmByCode(Previous(context, CodePurpose.Register), request.Code, Address(context), cancellation);
        context.Response.Cookies.Delete(cookies.Code(CodePurpose.Register), cookies.CodeOptions());
        Remember(context, await accounts.SignInAs(user.Id, cancellation));
        return Replies.Done(url: await Destination(await invites.Confirmed(user.Id, cancellation), cancellation));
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

    // Where an invite leads in its module, or null to stay.
    private async Task<string?> Destination(Invite? invite, CancellationToken cancellation)
    {
        return invite?.AppId is { } module && await apps.Find(module, cancellation) is { } app
            ? $"{config.Url(app.Subdomain)}{invite.ReturnPath}"
            : null;
    }

    private void Remember(HttpContext context, string secret)
        => context.Response.Cookies.Append(cookies.Session, secret, cookies.Options(sessions.CookieLifetime));

    private void Keep(HttpContext context, CodePurpose purpose, string secret)
        => context.Response.Cookies.Append(cookies.Code(purpose), secret, cookies.CodeOptions(codes.Lifetime));

    private string? Previous(HttpContext context, CodePurpose purpose)
        => context.Request.Cookies[cookies.Code(purpose)];

    private string Address(HttpContext context)
        => context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
}
