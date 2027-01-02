namespace Markwardt.Portal.Dev;

/// <summary>Makes new changes; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IChangeFactory
{
    /// <summary>
    /// Makes a change with what its discussion starts with and its first prepared prompt: open, or in Report, which
    /// nothing is done with until a developer opens it.
    /// </summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="lineId">The line, or null to decide later, which a rolling product has nothing to decide about.</param>
    /// <param name="reporterId">Who reports it, or empty for a cycle.</param>
    /// <param name="report">What the discussion starts with, or empty.</param>
    /// <param name="reportAttachmentIds">The files attached to it.</param>
    /// <param name="prompt">The first prompt, or empty for none.</param>
    /// <param name="promptAttachmentIds">The files attached to it.</param>
    /// <param name="isReport">Whether it is only reported, so that it is made in Report.</param>
    /// <returns>The result.</returns>
    ChangeData Create(SuiteState suite, ProductData product, string? lineId, string reporterId, string report, IReadOnlyList<string> reportAttachmentIds, string prompt, IReadOnlyList<string> promptAttachmentIds, bool isReport = false);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
/// <param name="rolling">The lines nobody chooses.</param>
/// <param name="pins">Records where each change starts.</param>
/// <param name="access">Says what role whoever adds it has.</param>
internal sealed class ChangeFactory(TimeProvider time, IRollingLines rolling, IPins pins, IAccess access) : IChangeFactory
{
    /// <inheritdoc />
    public ChangeData Create(SuiteState suite, ProductData product, string? lineId, string reporterId, string report, IReadOnlyList<string> reportAttachmentIds, string prompt, IReadOnlyList<string> promptAttachmentIds, bool isReport = false)
    {
        DateTimeOffset now = time.GetUtcNow();
        Role role = access.Actual(() => access.RoleOf(suite.Data, reporterId, product));

        // A title is seen by those who may not see prompts, so none is taken from one.
        string title = report.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "New Change";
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
            ReporterRole = role,
            State = isReport ? ChangeState.Report : ChangeState.Open,
            IsUnopened = isReport,
            StatusMinutes = 10,
            Created = now,
            Updated = now,
            CreditIds = reporterId.Length == 0 ? [] : [reporterId],
            Seen = reporterId.Length == 0 ? [] : new() { [reporterId] = now },
            Prepared = prompt.Length == 0 ? [] : [new() { Id = Ids.New(), Text = prompt, AuthorId = reporterId, AuthorRole = role, OwnerId = reporterId, IsFirst = true, AttachmentIds = [.. promptAttachmentIds] }],
        };
        suite.Changes.Add(change);

        // A report starts from its line as it is when it is opened.
        if (!isReport)
        {
            pins.Pin(suite, change);
        }

        return change;
    }
}
