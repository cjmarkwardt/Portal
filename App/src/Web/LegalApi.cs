namespace Markwardt.Portal;

/// <summary>
/// The Privacy and Terms pages, which anyone reads and administrators edit.
/// </summary>
internal sealed class LegalApi(ILegalPages pages) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/_portal/pages/{which}", Show);
        endpoints.MapGet("/_portal/admin/legal", (Delegate)Settings);
        endpoints.MapPost("/_portal/admin/legal", Save);
    }

    private async Task<IResult> Show(string which, CancellationToken cancellation)
        => await pages.Page(which, cancellation) is { } page ? Results.Json(page) : Results.NotFound();

    private async Task<LegalSettingsView> Settings(HttpContext context)
        => await pages.Settings(context.RequestAborted);

    private async Task<IResult> Save(LegalSettingsView request, CancellationToken cancellation)
    {
        await pages.Save(request, cancellation);
        return Replies.Done("Saved.");
    }
}
