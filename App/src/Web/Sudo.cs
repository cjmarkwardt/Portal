namespace Markwardt.Portal;

/// <summary>
/// Actions that put code on the machine ask for the password again unless it was just given.
/// </summary>
internal interface ISudo
{
    /// <summary>Gets the field to put in a form that needs it.</summary>
    Html Field(HttpContext context);

    /// <summary>Stops the request unless the password was given lately or comes with it.</summary>
    Task Require(HttpContext context);
}

/// <inheritdoc />
internal sealed class Sudo(ISessionStore sessions, IPasswords passwords, ILoginThrottle throttle, TimeProvider time) : ISudo
{
    private readonly TimeSpan window = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public Html Field(HttpContext context)
        => IsRecent(Viewer.Of(context)!.Session) ? Html.Empty : Page.Field("Your password", "confirm_password", "password", autocomplete: "current-password");

    /// <inheritdoc />
    public async Task Require(HttpContext context)
    {
        Viewer viewer = Viewer.Of(context)!;
        if (IsRecent(viewer.Session))
        {
            return;
        }

        string password = (await context.Request.ReadFormAsync(context.RequestAborted))["confirm_password"].ToString();
        string address = context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
        // Counted per session, apart from signing in, so that strangers' guesses there do not block this.
        string attempt = $"confirm:{viewer.Session.Id}";
        if (!throttle.IsAllowed(attempt, address))
        {
            throw new PortalException("Too many failed attempts. Wait 15 minutes and try again.");
        }

        if (!passwords.Verify(viewer.User.PasswordHash, password))
        {
            throttle.Fail(attempt, address);
            throw new PortalException(password.Length == 0 ? "Enter your password to do this." : "Your password is wrong.");
        }

        await sessions.Confirm(viewer.Session.Id, context.RequestAborted);
    }

    private bool IsRecent(Session session)
        => time.GetUtcNow() - session.Confirmed < window;
}
