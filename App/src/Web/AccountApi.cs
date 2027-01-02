namespace Markwardt.Portal;

/// <summary>
/// What a user does with their own account.
/// </summary>
internal sealed class AccountApi(IAccountService accounts, IPasskeys passkeys, IPasskeyStore keys, IAvatarStore avatars, ICodes codes, IPortalCookies cookies, IAccountDeletion deletion, IDataExport data, TimeProvider time, ILogger<AccountApi> logger) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/_portal/account/name", SetName);
        endpoints.MapPost("/_portal/account/email", (HttpContext context, ChangeEmailRequest request) => Steady.Take(RequestEmail(context, request)));
        endpoints.MapPost("/_portal/account/email/code", ConfirmEmail);
        endpoints.MapPost("/_portal/account/password", ChangePassword);
        endpoints.MapPost("/_portal/account/delete", Delete);
        endpoints.MapGet("/_portal/account/deletion", (Delegate)Warnings);
        endpoints.MapGet("/_portal/account/data", (Delegate)Data);
        endpoints.MapPost("/_portal/account/avatar", (Delegate)SetAvatar);
        endpoints.MapDelete("/_portal/account/avatar", (Delegate)RemoveAvatar);
        endpoints.MapGet("/_portal/account/passkeys", (Delegate)List);
        endpoints.MapPost("/_portal/account/passkeys/confirm", (Delegate)ProveWho);
        endpoints.MapPost("/_portal/account/passkeys/begin", Begin);
        endpoints.MapPost("/_portal/account/passkeys", Add);
        endpoints.MapPost("/_portal/account/passkeys/{id}/name", Rename);
        endpoints.MapDelete("/_portal/account/passkeys/{id}", Remove);
    }

    private async Task<IResult> SetName(HttpContext context, NameRequest request)
    {
        await accounts.SetName(Id(context), request.Name, context.RequestAborted);
        return Replies.Done("Saved.");
    }

    private async Task<IResult> RequestEmail(HttpContext context, ChangeEmailRequest request)
    {
        Proof proof = await Shown(context, request.Password, request.Passkey);
        string cookie = cookies.Code(CodePurpose.Email);
        if (await accounts.RequestEmail(Id(context), request.Email, proof, Session(context), Address(context), context.Request.Cookies[cookie], context.RequestAborted) is not { } secret)
        {
            return Replies.Done("Address changed.");
        }

        context.Response.Cookies.Append(cookie, secret, cookies.CodeOptions(codes.Lifetime));
        return Replies.Done("Enter the code we mailed to the new address.", code: true);
    }

    private async Task<IResult> ConfirmEmail(HttpContext context, CodeRequest request)
    {
        string cookie = cookies.Code(CodePurpose.Email);
        await accounts.ConfirmEmail(Id(context), context.Request.Cookies[cookie], request.Code, Session(context), Address(context), context.RequestAborted);
        context.Response.Cookies.Delete(cookie, cookies.CodeOptions());
        return Replies.Done("Address changed.");
    }

    private async Task<IResult> ChangePassword(HttpContext context, NewPasswordRequest request)
    {
        if (request.Password != request.Again)
        {
            throw new PortalException("The two passwords differ.");
        }

        Proof proof = await Shown(context, request.Current, request.Passkey);
        await accounts.ChangePassword(Id(context), proof, request.Password, Session(context), context.RequestAborted);
        return Replies.Done("Password changed. Other sessions logged out.");
    }

    private async Task<DeletionView> Warnings(HttpContext context)
        => new() { Warnings = await deletion.Warnings(Id(context), context.RequestAborted) };

    private async Task<IResult> Data(HttpContext context)
    {
        bool isBegun = false;
        try
        {
            await data.Write(
                Id(context),
                () =>
                {
                    isBegun = true;
                    context.Response.ContentType = "application/zip";
                    context.Response.Headers.ContentDisposition = $"attachment; filename=my-data-{time.GetUtcNow():yyyy-MM-dd}.zip";
                    return context.Response.Body;
                },
                context.RequestAborted);
        }
        catch (Exception exception) when (isBegun)
        {
            // Cut off rather than ended, so that the browser says it failed.
            if (!context.RequestAborted.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Writing a download of an account's data failed.");
            }

            context.Abort();
        }

        return Results.Empty;
    }

    private async Task<IResult> Delete(HttpContext context, DeleteAccountRequest request)
    {
        Proof proof = await Shown(context, request.Password, request.Passkey);
        await accounts.DeleteOwn(Id(context), proof, Session(context), request.WithContent, context.RequestAborted);
        context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        return Replies.Done();
    }

    private async Task<IResult> SetAvatar(HttpContext context)
    {
        using MemoryStream image = new();
        byte[] buffer = new byte[16 * 1024];
        int read;
        while ((read = await context.Request.Body.ReadAsync(buffer, context.RequestAborted)) > 0 && image.Length <= avatars.MaximumBytes)
        {
            image.Write(buffer, 0, read);
        }

        await avatars.Set(Id(context), image.ToArray(), context.RequestAborted);
        return Replies.Done("Saved.");
    }

    private async Task<IResult> RemoveAvatar(HttpContext context)
    {
        await avatars.Remove(Id(context), context.RequestAborted);
        return Replies.Done("Removed.");
    }

    private async Task<IReadOnlyList<PasskeyRow>> List(HttpContext context)
        => [.. (await keys.List(Id(context), context.RequestAborted)).Select(key => new PasskeyRow { Id = Convert.ToHexString(key.CredentialId), Name = key.Name ?? string.Empty, Created = key.CreatedAt })];

    // What asks who it is again takes a passkey as well as the password.
    private async Task<PasskeyChallenge> ProveWho(HttpContext context)
        => await passkeys.Challenge(context, Viewer.Of(context)!.User, Session(context), context.RequestAborted);

    private async Task<PasskeyChallenge> Begin(HttpContext context, PasswordRequest request)
    {
        Proof proof = await Shown(context, request.Password, request.Passkey);
        User user = await accounts.Reauthenticate(Id(context), proof, Session(context), context.RequestAborted);
        return await passkeys.Register(context, user, Session(context), context.RequestAborted);
    }

    private async Task<IResult> Add(HttpContext context, AddPasskeyRequest request)
    {
        await passkeys.Add(context, Viewer.Of(context)!.User!, Session(context), request.Passkey, request.Name, context.RequestAborted);
        return Replies.Done("Passkey added.");
    }

    private async Task<IResult> Rename(HttpContext context, string id, NameRequest request)
    {
        await keys.Rename(Id(context), Credential(id), PersonName.Required(request.Name), context.RequestAborted);
        return Replies.Done("Renamed.");
    }

    private async Task<IResult> Remove(HttpContext context, string id)
    {
        await keys.Delete(Id(context), Credential(id), context.RequestAborted);
        return Replies.Done("Removed.");
    }

    private async Task<Proof> Shown(HttpContext context, string? password, PasskeyAnswer? passkey)
        => passkey is null
            ? new Proof { Password = password ?? string.Empty }
            : new Proof { PasskeyOwner = await passkeys.Verify(context, passkey, Id(context), Session(context), context.RequestAborted) };

    private byte[] Credential(string id)
        => id.Length is > 0 and <= 2048 && id.Length % 2 == 0 && id.All(char.IsAsciiHexDigit)
            ? Convert.FromHexString(id)
            : throw new PortalException("There is no such passkey.");

    private string Address(HttpContext context)
        => context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;

    private string Id(HttpContext context)
        => Viewer.Of(context)!.User!.Id;

    private string Session(HttpContext context)
        => Viewer.Of(context)!.Session!.Id;
}
