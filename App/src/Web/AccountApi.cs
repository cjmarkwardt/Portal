namespace Markwardt.Portal;

/// <summary>
/// What a user does with their own account.
/// </summary>
internal sealed class AccountApi(IAccountService accounts, IPortalCookies cookies) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/account/name", SetName);
        endpoints.MapPost("/api/account/email", RequestEmail);
        endpoints.MapPost("/api/account/password", ChangePassword);
        endpoints.MapPost("/api/account/delete", Delete);
        endpoints.MapGet("/api/email", ShowEmail);
        endpoints.MapPost("/api/email", ConfirmEmail);
    }

    private async Task<IResult> SetName(HttpContext context, NameRequest request)
    {
        await accounts.SetName(Id(context), request.Name, true, context.RequestAborted);
        return Replies.Done("Saved.");
    }

    private async Task<IResult> RequestEmail(HttpContext context, ChangeEmailRequest request)
    {
        await accounts.RequestEmail(Id(context), request.Email, request.Password, Viewer.Of(context)!.Session!.Id, context.RequestAborted);
        return Replies.Done("Check the new address for a link to confirm it.");
    }

    private async Task<IResult> ChangePassword(HttpContext context, NewPasswordRequest request)
    {
        if (request.Password != request.Again)
        {
            throw new PortalException("The two passwords differ.");
        }

        await accounts.ChangePassword(Id(context), request.Current ?? string.Empty, request.Password, Viewer.Of(context)!.Session!.Id, context.RequestAborted);
        return Replies.Done("Password changed. Other sessions signed out.");
    }

    private async Task<IResult> Delete(HttpContext context, PasswordRequest request)
    {
        await accounts.DeleteOwn(Id(context), request.Password, Viewer.Of(context)!.Session!.Id, context.RequestAborted);
        context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        return Replies.Done(url: "/login");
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

    private string Id(HttpContext context)
        => Viewer.Of(context)!.User!.Id;
}
