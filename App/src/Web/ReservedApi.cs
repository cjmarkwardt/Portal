namespace Markwardt.Portal;

/// <summary>
/// What the portal answers under its reserved path, on its own host and on every module's: who is looking, avatars,
/// and people by name, with their checkmarks. Module code does nothing for any of it.
/// </summary>
internal interface IReservedApi
{
    /// <summary>Answers a request, when it asks for one of these.</summary>
    /// <param name="context">The request.</param>
    /// <param name="path">What follows the reserved path.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>Whether it was answered.</returns>
    Task<bool> Handle(HttpContext context, PathString path, PortalCaller caller);
}

/// <inheritdoc />
internal sealed class ReservedApi(IUserStore users, IAvatarStore avatars, IAccountService accounts, IMessageService messages, PortalConfig config) : IReservedApi
{
    private readonly int most = 200;

    /// <inheritdoc />
    public async Task<bool> Handle(HttpContext context, PathString path, PortalCaller caller)
    {
        string[] parts = (path.Value ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
        bool read = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
        IResult? result = parts switch
        {
            ["me"] when read => await Me(context, caller),
            ["avatar", string id] when read => await Avatar(context, id),
            ["people"] when read => await People(context, caller),
            ["people", string id, "verify"] when HttpMethods.IsPost(context.Request.Method) => await Verify(context, caller, id),
            _ => null,
        };
        if (result is null)
        {
            return false;
        }

        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        await result.ExecuteAsync(context);
        return true;
    }

    private async Task<IResult> Me(HttpContext context, PortalCaller caller)
    {
        context.Response.Headers.CacheControl = "no-store";
        string portal = caller.IsLocal ? string.Empty : config.PortalUrl;
        if (caller.User is not { } user)
        {
            return Results.Json(new PortalMeView
            {
                PortalUrl = $"{portal}/",
                SignInUrl = caller.IsLocal ? null : caller.OnModule ? $"{PortalProtocol.ReservedPath}/signin" : "/login",
            });
        }

        return Results.Json(new PortalMeView
        {
            SignedIn = true,
            Id = user.Id,
            Name = user.Name,
            Email = user.Email,
            Avatar = user.AvatarVersion,
            NeedsName = user.Name.Length == 0 || await users.IsNameShared(user.Id, context.RequestAborted),
            Messages = await messages.Unread(user.Id, context.RequestAborted),
            PortalUrl = $"{portal}/",
            AccountUrl = $"{portal}/account",
            MessagesUrl = $"{portal}/messages",
            SignOutUrl = $"{portal}/logout",
        });
    }

    // Shown wherever a name is, to anyone who has the identifier.
    private async Task<IResult> Avatar(HttpContext context, string id)
    {
        if (await avatars.Find(id, context.RequestAborted) is not { } avatar)
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.NotFound();
        }

        // An address that names the version never changes what it shows.
        context.Response.Headers.CacheControl = context.Request.Query["v"] == avatar.Version ? "private, max-age=31536000, immutable" : "private, no-cache";
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        return Results.Bytes(avatar.Image, avatar.Type);
    }

    private async Task<IResult> People(HttpContext context, PortalCaller caller)
    {
        context.Response.Headers.CacheControl = "no-store";
        List<PersonView> found = [];
        foreach (string id in context.Request.Query["ids"].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries).Distinct().Take(most))
        {
            // An account that is not confirmed is not yet anyone others see.
            if (await users.Find(id, context.RequestAborted) is { IsUnconfirmed: false } user)
            {
                found.Add(Describe(user, caller));
            }
        }

        return Results.Json(found);
    }

    private async Task<IResult> Verify(HttpContext context, PortalCaller caller, string id)
    {
        context.Response.Headers.CacheControl = "no-store";

        // A browser names the page a change is sent from, and lets no other site, a module's neighbor included, add a header of its own.
        if (context.Request.Headers[PortalSite.ApiHeader] != "1" || !string.Equals(context.Request.Headers.Origin.ToString(), caller.Origin, StringComparison.OrdinalIgnoreCase))
        {
            return Replies.Refused("Reload the page and try again.");
        }

        if (!caller.Access.CanVerify)
        {
            return Replies.Refused("Only administrators and verifiers can do this.", caller.User is null ? StatusCodes.Status401Unauthorized : StatusCodes.Status403Forbidden);
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = 4096;
        }

        try
        {
            VerifyRequest request = await context.Request.ReadFromJsonAsync<VerifyRequest>(context.RequestAborted) ?? throw new JsonException();
            await accounts.SetVerified(id, request.Verified, request.Name, context.RequestAborted);
        }
        catch (PortalException exception)
        {
            return Replies.Refused(exception.Message);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return Replies.Refused("That request is not understood.");
        }

        return Results.Json(Describe((await users.Find(id, context.RequestAborted))!, caller));
    }

    private PersonView Describe(User user, PortalCaller caller)
        => new()
        {
            Id = user.Id,
            Name = user.Name,
            Avatar = user.AvatarVersion,
            IsVerified = user.IsVerified,
            IsDisabled = user.IsDisabled,
            CanVerify = caller.Access.CanVerify,
            MessageUrl = caller.User is { } own && own.Id != user.Id && !user.IsDisabled ? $"{(caller.IsLocal ? string.Empty : config.PortalUrl)}/messages?to={Uri.EscapeDataString(user.Id)}" : null,
        };
}
