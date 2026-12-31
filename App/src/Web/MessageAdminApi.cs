namespace Markwardt.Portal;

/// <summary>
/// The limits on messages, and the reported ones: copies of what was reported, the only messages an administrator sees.
/// </summary>
internal sealed class MessageAdminApi(IMessagePolicy policy, IReportService reports) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/_portal/admin/messaging", (Delegate)Settings);
        endpoints.MapPost("/_portal/admin/messaging", Configure);
        endpoints.MapGet("/_portal/admin/reports", (Delegate)List);
        endpoints.MapPost("/_portal/admin/reports/{id:long}/settle", Settle);
        endpoints.MapGet("/_portal/admin/reports/{id:long}/files/{file}", File);
    }

    private async Task<MessagingSettingsView> Settings(HttpContext context)
        => await policy.Settings(context.RequestAborted);

    private async Task<IResult> Configure(MessagingSettingsView request, CancellationToken cancellation)
    {
        await policy.Configure(request, cancellation);
        return Replies.Done("Saved.");
    }

    private async Task<IReadOnlyList<ReportRow>> List(HttpContext context)
        => await reports.List(context.RequestAborted);

    private async Task<IResult> Settle(long id, CancellationToken cancellation)
    {
        await reports.Settle(id, cancellation);
        return Replies.Done("Report settled.");
    }

    private async Task<IResult> File(HttpContext context, long id, string file)
    {
        (string path, string name) = await reports.File(id, file, context.RequestAborted);
        return MessageApi.Attachment(context, path, name);
    }
}
