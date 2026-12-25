namespace Markwardt.Portal;

/// <summary>
/// What apps can ask of the portal, on its local socket only.
/// </summary>
internal interface IAppApi
{
    /// <summary>Adds the endpoints.</summary>
    void Map(IEndpointRouteBuilder endpoints);
}

/// <inheritdoc />
internal sealed class AppApi(IAppStore apps, IUserStore users, IAccessService access, IMailService mail, PortalConfig config) : IAppApi
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder api = endpoints.MapGroup("/api");
        api.MapGet("/app", (HttpContext context) => As(context, Details));
        api.MapGet("/users", (HttpContext context) => As(context, async app =>
        {
            List<PortalUser> found = [];
            foreach (User user in (await users.List(context.RequestAborted)).Where(IsActive))
            {
                found.Add((await access.For(user.Id, context.RequestAborted)).Describe(user, app.Manifest));
            }

            return Json(found);
        }));
        api.MapGet("/users/{id}", (HttpContext context, string id) => As(context, async app =>
            await users.Find(id, context.RequestAborted) is { } user && IsActive(user)
                ? Json((await access.For(user.Id, context.RequestAborted)).Describe(user, app.Manifest))
                : Results.NotFound()));
        api.MapPost("/mail", (HttpContext context) => As(context, async app =>
        {
            try
            {
                MailMessage message = await context.Request.ReadFromJsonAsync<MailMessage>(PortalProtocol.Json, context.RequestAborted)
                    ?? throw new PortalException("The request has no message.");
                await mail.Queue(
                    new OutgoingMail
                    {
                        AppId = app.Id,
                        SenderName = app.SenderName ?? app.Manifest.Name,
                        SenderAddress = app.SenderAddress,
                        To = message.To,
                        ReplyTo = message.ReplyTo,
                        Subject = message.Subject,
                        Text = message.Text,
                        Html = message.Html,
                    },
                    context.RequestAborted);
                return Results.Accepted();
            }
            catch (Exception exception) when (exception is PortalException or JsonException)
            {
                return Results.Text(exception.Message, statusCode: StatusCodes.Status400BadRequest);
            }
        }));
    }

    private Task<IResult> Details(AppRecord app)
        => Task.FromResult(Json(new PortalAppDetails
        {
            Id = app.Id,
            Name = app.Manifest.Name,
            Url = config.Url(app.Subdomain),
            PortalUrl = config.PortalUrl,
        }));

    private bool IsActive(User user)
        => !user.IsDisabled && user.PasswordHash is not null;

    private IResult Json<T>(T value)
        => Results.Json(value, PortalProtocol.Json);

    private async Task As(HttpContext context, Func<AppRecord, Task<IResult>> action)
    {
        string header = context.Request.Headers.Authorization.ToString();
        AppRecord? app = header.StartsWith("Bearer ", StringComparison.Ordinal) ? await apps.FindByKey(header["Bearer ".Length..], context.RequestAborted) : null;
        IResult result = app is null ? Results.Unauthorized() : await action(app);
        await result.ExecuteAsync(context);
    }
}
