namespace Markwardt.Portal;

/// <summary>
/// Messages, their files and push, for the signed-in account. Every rule is the services'.
/// </summary>
internal sealed class MessageApi(IMessageService messages, IUploadService uploads, IPartUploads parts, IReportService reports, IPushService push) : IEndpointGroup
{
    /// <summary>Gets the path files are uploaded to, whose size the endpoint itself limits.</summary>
    public static string UploadPath { get; } = "/api/messages/files";

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/messages", (Delegate)Overview);
        endpoints.MapGet("/api/messages/people", People);
        endpoints.MapGet("/api/messages/with/{id}", Conversation);
        endpoints.MapPost("/api/messages/with/{id}", Send);
        endpoints.MapPost("/api/messages/with/{id}/read", Read);
        endpoints.MapDelete("/api/messages/{id:long}", Delete);
        endpoints.MapPost("/api/messages/{id:long}/report", Report);
        endpoints.MapPost("/api/messages/contacts/{id}", (HttpContext context, string id) => Contact(context, id, true));
        endpoints.MapDelete("/api/messages/contacts/{id}", (HttpContext context, string id) => Contact(context, id, false));
        endpoints.MapPost("/api/messages/blocks/{id}", (HttpContext context, string id) => Block(context, id, true));
        endpoints.MapDelete("/api/messages/blocks/{id}", (HttpContext context, string id) => Block(context, id, false));
        endpoints.MapPost(UploadPath, (Delegate)Upload);
        endpoints.MapGet("/api/messages/files/{id}", Download);
        endpoints.MapDelete("/api/messages/files/{id}", Remove);
        endpoints.MapGet("/api/messages/push", (Delegate)PushKey);
        endpoints.MapPost("/api/messages/push", Subscribe);
        endpoints.MapPost("/api/messages/push/state", State);
        endpoints.MapPost("/api/messages/push/off", Unsubscribe);
    }

    private async Task<MessagesView> Overview(HttpContext context)
        => await messages.Overview(Id(context), context.RequestAborted);

    private async Task<IReadOnlyList<MessagePerson>> People(HttpContext context, string query = "")
        => await messages.People(Id(context), query, context.RequestAborted);

    private async Task<ConversationView> Conversation(HttpContext context, string id, long? before = null)
        => await messages.Conversation(Id(context), Admin(context), id, before, context.RequestAborted);

    private async Task<IResult> Send(HttpContext context, string id, SendMessageRequest request)
    {
        await messages.Send(Id(context), Admin(context), id, request.Text ?? string.Empty, request.Files ?? [], context.RequestAborted);
        return Replies.Done();
    }

    private async Task<IResult> Read(HttpContext context, string id)
    {
        await messages.MarkRead(Id(context), id, context.RequestAborted);
        return Replies.Done();
    }

    private async Task<IResult> Delete(HttpContext context, long id)
    {
        await messages.Delete(Id(context), id, context.RequestAborted);
        return Replies.Done();
    }

    private async Task<IResult> Report(HttpContext context, long id)
    {
        await reports.Report(Id(context), id, context.RequestAborted);
        return Replies.Done("Reported to the administrators.");
    }

    private async Task<IResult> Contact(HttpContext context, string id, bool saved)
    {
        await messages.SetContact(Id(context), id, saved, context.RequestAborted);
        return Replies.Done();
    }

    private async Task<IResult> Block(HttpContext context, string id, bool blocked)
    {
        await messages.SetBlocked(Id(context), id, blocked, context.RequestAborted);
        return Replies.Done();
    }

    // The file, or with upload, offset and size a part of it, is the body itself, so that none is held in memory.
    private async Task<IResult> Upload(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;
        bool admin = Admin(context);
        if (context.Request.ContentLength is not { } length)
        {
            return Replies.Refused("The size of the file is not given.", StatusCodes.Status411LengthRequired);
        }

        string upload = context.Request.Query["upload"].ToString();
        long whole = upload.Length == 0 ? length : Number(context, "size");
        long? largest = await uploads.Largest(admin, cancellation);
        if (whole > largest)
        {
            return Replies.Refused("That file is too large.", StatusCodes.Status413PayloadTooLarge);
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = upload.Length > 0 ? PartUpload.LargestPart : largest is null ? null : length;
        }

        try
        {
            string userId = Id(context);
            string to = context.Request.Query["to"].ToString();
            string name = context.Request.Query["name"].ToString();
            IPAddress? address = context.Connection.RemoteIpAddress;
            if (upload.Length == 0)
            {
                return Results.Json(await uploads.Upload(userId, admin, to, name, context.Request.Body, length, address, cancellation));
            }

            (string folder, long allowance) = await uploads.Prepare(userId, admin, to, whole, address, cancellation);
            PartTaken<MessageFileRow> taken = await parts.Take(
                new() { Folder = folder, Owner = userId, Id = upload, Size = whole, Offset = Number(context, "offset"), Allowance = allowance },
                context.Request.Body,
                length,
                (content, token) => uploads.Upload(userId, admin, to, name, content, whole, address, token),
                cancellation);
            return taken.Answer is { } file ? Results.Json(file) : Results.Json(new { received = taken.Received });
        }
        catch (Exception exception) when (exception is PortalException or PartException)
        {
            // Answering while the file is still on its way ends the connection before the browser hears why.
            await context.Request.Body.CopyToAsync(Stream.Null, cancellation);
            return Replies.Refused(exception.Message, exception is PartException part ? part.Status : StatusCodes.Status400BadRequest);
        }
    }

    // A number the query gives, or one nothing takes.
    private long Number(HttpContext context, string key)
        => long.TryParse(context.Request.Query[key], NumberStyles.None, CultureInfo.InvariantCulture, out long number) ? number : -1;

    private async Task<IResult> Download(HttpContext context, string id)
    {
        (string path, string name) = await uploads.Find(Id(context), id, context.RequestAborted);
        return Attachment(context, path, name);
    }

    private async Task<IResult> Remove(HttpContext context, string id)
    {
        await uploads.Remove(Id(context), id, context.RequestAborted);
        return Replies.Done();
    }

    private async Task<PushKeyView> PushKey(HttpContext context)
        => new() { Key = await push.PublicKey(context.RequestAborted) };

    private async Task<PushStateView> State(HttpContext context, PushRequest request)
        => new() { On = await push.IsOn(Session(context), request.Endpoint, context.RequestAborted) };

    private async Task<IResult> Subscribe(HttpContext context, PushRequest request)
    {
        await push.Subscribe(Id(context), Session(context), request, context.RequestAborted);
        return Replies.Done();
    }

    private async Task<IResult> Unsubscribe(HttpContext context, PushRequest request)
    {
        await push.Unsubscribe(Id(context), request.Endpoint, context.RequestAborted);
        return Replies.Done();
    }

    /// <summary>Hands out a file only to be saved, never to be shown as a page of the portal.</summary>
    internal static IResult Attachment(HttpContext context, string path, string name)
    {
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        return Results.File(path, "application/octet-stream", name);
    }

    private bool Admin(HttpContext context)
        => Viewer.Of(context)!.Access.IsAdmin;

    // Local administration has no account, so it has no messages.
    private string Id(HttpContext context)
        => Viewer.Of(context)?.User?.Id ?? throw new PortalException("Sign in with an account for messages.");

    private string Session(HttpContext context)
        => Viewer.Of(context)!.Session!.Id;
}
