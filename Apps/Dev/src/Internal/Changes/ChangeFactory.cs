namespace Markwardt.Portal.Dev;

/// <summary>Makes new changes; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IChangeFactory
{
    /// <summary>Makes an open change with what its discussion starts with and its first prepared prompt.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="lineId">The line, or null to decide later, which a rolling product has nothing to decide about.</param>
    /// <param name="reporterId">Who reports it.</param>
    /// <param name="report">What the discussion starts with, or empty.</param>
    /// <param name="reportAttachmentIds">The files attached to it.</param>
    /// <param name="prompt">The first prompt, or empty for none.</param>
    /// <param name="promptAttachmentIds">The files attached to it.</param>
    /// <returns>The result.</returns>
    ChangeData Create(SuiteState suite, ProductData product, string? lineId, string reporterId, string report, IReadOnlyList<string> reportAttachmentIds, string prompt, IReadOnlyList<string> promptAttachmentIds);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
/// <param name="rolling">The lines nobody chooses.</param>
/// <param name="pins">Records where each change starts.</param>
internal sealed class ChangeFactory(TimeProvider time, IRollingLines rolling, IPins pins) : IChangeFactory
{
    /// <inheritdoc />
    public ChangeData Create(SuiteState suite, ProductData product, string? lineId, string reporterId, string report, IReadOnlyList<string> reportAttachmentIds, string prompt, IReadOnlyList<string> promptAttachmentIds)
    {
        DateTimeOffset now = time.GetUtcNow();
        string title = (report.Length > 0 ? report : prompt).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Change";
        ChangeData change = new()
        {
            Id = Ids.New(),
            Number = ++product.NextNumber,
            ProductId = product.Id,
            LineId = lineId ?? rolling.Only(suite, product),
            Title = title.Length <= 80 ? title : title[..80] + "...",
            Report = report,
            ReportAttachmentIds = [.. reportAttachmentIds],
            ReporterId = reporterId,
            State = ChangeState.Open,
            Created = now,
            Updated = now,
            CreditIds = [reporterId],
            TrackerIds = [reporterId],
            Seen = { [reporterId] = now },
            Prepared = prompt.Length == 0 ? [] : [new() { Id = Ids.New(), Text = prompt, AuthorId = reporterId, IsFirst = true, AttachmentIds = [.. promptAttachmentIds] }],
        };
        suite.Changes.Add(change);
        pins.Pin(suite, change);
        return change;
    }
}
