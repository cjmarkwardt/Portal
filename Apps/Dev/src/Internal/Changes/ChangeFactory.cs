namespace Markwardt.Portal.Dev;

/// <summary>Makes new changes; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IChangeFactory
{
    /// <summary>Makes an open change with its report as the first prepared prompt.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="lineId">The line, or null to decide later, which a rolling product has nothing to decide about.</param>
    /// <param name="reporterId">Who reports it.</param>
    /// <param name="text">The text.</param>
    /// <param name="attachmentIds">The attached files.</param>
    /// <returns>The result.</returns>
    ChangeData Create(SuiteState suite, ProductData product, string? lineId, string reporterId, string text, IReadOnlyList<string> attachmentIds);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
/// <param name="rolling">The lines nobody chooses.</param>
internal sealed class ChangeFactory(TimeProvider time, IRollingLines rolling) : IChangeFactory
{
    /// <inheritdoc />
    public ChangeData Create(SuiteState suite, ProductData product, string? lineId, string reporterId, string text, IReadOnlyList<string> attachmentIds)
    {
        DateTimeOffset now = time.GetUtcNow();
        string title = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Change";
        ChangeData change = new()
        {
            Id = Ids.New(),
            Number = ++product.NextNumber,
            ProductId = product.Id,
            LineId = lineId ?? rolling.Only(suite, product),
            Title = title.Length <= 80 ? title : title[..80] + "...",
            Report = text,
            ReporterId = reporterId,
            State = ChangeState.Open,
            Created = now,
            Updated = now,
            CreditIds = [reporterId],
            TrackerIds = [reporterId],
            Seen = { [reporterId] = now },
            Prepared = [new() { Id = Ids.New(), Text = text, AuthorId = reporterId, IsFirst = true, AttachmentIds = [.. attachmentIds] }],
        };
        return suite.Changes.Add(change);
    }
}
