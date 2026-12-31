namespace Markwardt.Portal;

/// <summary>
/// The Privacy and Terms pages, which anyone reads and administrators edit.
/// </summary>
internal sealed class LegalApi(ILegalPages pages) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/pages/{which}", Show);
        endpoints.MapGet("/api/admin/legal", (Delegate)Settings);
        endpoints.MapPost("/api/admin/legal", Save);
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
