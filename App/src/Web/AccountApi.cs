namespace Markwardt.Portal;

/// <summary>
/// What a user does with their own account.
/// </summary>
internal sealed class AccountApi(IAccountService accounts, IPasskeys passkeys, IPasskeyStore keys, IAvatarStore avatars, IPortalCookies cookies, IAccountDeletion deletion, IDataExport data, TimeProvider time) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/account/name", SetName);
        endpoints.MapPost("/api/account/email", (HttpContext context, ChangeEmailRequest request) => Steady.Take(RequestEmail(context, request)));
        endpoints.MapPost("/api/account/password", ChangePassword);
        endpoints.MapPost("/api/account/delete", Delete);
        endpoints.MapGet("/api/account/deletion", (Delegate)Warnings);
        endpoints.MapGet("/api/account/data", (Delegate)Data);
        endpoints.MapPost("/api/account/avatar", (Delegate)SetAvatar);
        endpoints.MapDelete("/api/account/avatar", (Delegate)RemoveAvatar);
        endpoints.MapGet("/api/account/passkeys", (Delegate)List);
        endpoints.MapPost("/api/account/passkeys/confirm", (Delegate)ProveWho);
        endpoints.MapPost("/api/account/passkeys/begin", Begin);
        endpoints.MapPost("/api/account/passkeys", Add);
        endpoints.MapPost("/api/account/passkeys/{id}/name", Rename);
        endpoints.MapDelete("/api/account/passkeys/{id}", Remove);
        endpoints.MapGet("/api/email", ShowEmail);
        endpoints.MapPost("/api/email", ConfirmEmail);
    }

    private async Task<IResult> SetName(HttpContext context, NameRequest request)
    {
        await accounts.SetName(Id(context), request.Name, context.RequestAborted);
        return Replies.Done("Saved.");
    }

    private async Task<IResult> RequestEmail(HttpContext context, ChangeEmailRequest request)
    {
        Proof proof = await Shown(context, request.Password, request.Passkey);
        return Replies.Done(await accounts.RequestEmail(Id(context), request.Email, proof, Session(context), context.RequestAborted)
            ? "Address changed."
            : "Check the new address for a link to confirm it.");
    }

    private async Task<IResult> ChangePassword(HttpContext context, NewPasswordRequest request)
    {
        if (request.Password != request.Again)
        {
            throw new PortalException("The two passwords differ.");
        }

        Proof proof = await Shown(context, request.Current, request.Passkey);
        await accounts.ChangePassword(Id(context), proof, request.Password, Session(context), context.RequestAborted);
        return Replies.Done("Password changed. Other sessions signed out.");
    }

    private async Task<DeletionView> Warnings(HttpContext context)
        => new() { Warnings = await deletion.Warnings(Id(context), context.RequestAborted) };

    private async Task<IResult> Data(HttpContext context)
        => Results.File(await data.Build(Id(context), context.RequestAborted), "application/zip", $"my-data-{time.GetUtcNow():yyyy-MM-dd}.zip");

    private async Task<IResult> Delete(HttpContext context, DeleteAccountRequest request)
    {
        Proof proof = await Shown(context, request.Password, request.Passkey);
        await accounts.DeleteOwn(Id(context), proof, Session(context), request.WithContent, context.RequestAborted);
        context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        return Replies.Done(url: "/login");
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

    private async Task<IResult> ShowEmail(HttpContext context, string token = "")
        => await accounts.FindEmailChange(Id(context), token, context.RequestAborted) is { } email
            ? Results.Json(new EmailChangeView { Email = email })
            : Replies.Refused("This link no longer works for this account.");

    private async Task<IResult> ConfirmEmail(HttpContext context, TokenRequest request)
    {
        await accounts.ConfirmEmail(Id(context), request.Token ?? string.Empty, context.RequestAborted);
        return Replies.Done("Address changed.");
    }

    private async Task<Proof> Shown(HttpContext context, string? password, PasskeyAnswer? passkey)
        => passkey is null
            ? new Proof { Password = password ?? string.Empty }
            : new Proof { PasskeyOwner = await passkeys.Verify(context, passkey, Id(context), Session(context), context.RequestAborted) };

    private byte[] Credential(string id)
        => id.Length is > 0 and <= 2048 && id.Length % 2 == 0 && id.All(char.IsAsciiHexDigit)
            ? Convert.FromHexString(id)
            : throw new PortalException("There is no such passkey.");

    private string Id(HttpContext context)
        => Viewer.Of(context)!.User!.Id;

    private string Session(HttpContext context)
        => Viewer.Of(context)!.Session!.Id;
}
