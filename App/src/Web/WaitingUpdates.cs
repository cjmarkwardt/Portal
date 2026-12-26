namespace Markwardt.Portal;

/// <summary>
/// The updates that take effect at the next restart.
/// </summary>
internal interface IWaitingUpdates
{
    /// <summary>Makes a card that lists them with a way to drop each and to restart, or nothing when there are none.</summary>
    Task<Html> Card(HttpContext context);
}

/// <inheritdoc />
internal sealed class WaitingUpdates(IAppStore apps, IPortalUpdater updater) : IWaitingUpdates
{
    /// <inheritdoc />
    public async Task<Html> Card(HttpContext context)
    {
        List<Html> rows = [.. (await apps.List(context.RequestAborted))
            .Where(app => app.PendingVersion is not null)
            .Select(app => Row(context, $"{app.Manifest.Name} {app.PendingVersion}", $"/admin/modules/{app.Id}/cancel"))];
        if (updater.Queued is { } version)
        {
            rows.Add(Row(context, $"Portal {version}", "/admin/system/cancel"));
        }

        return rows.Count == 0
            ? Html.Empty
            : Html.Of($"""
                <div class="card waiting"><h2>{rows.Count} {(rows.Count == 1 ? "update" : "updates")} waiting</h2><table>{rows}</table>
                {Page.Button(context, "/admin/system/restart", "Restart", string.Empty)}</div>
                """);
    }

    private Html Row(HttpContext context, string name, string cancel)
        => Html.Of($"""<tr><td>{name}</td><td class="end">{Page.Button(context, cancel, "Cancel")}</td></tr>""");
}
