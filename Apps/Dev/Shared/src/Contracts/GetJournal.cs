namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The journal of a minor line, a major line, a product or a suite: the narrowest that is named.
/// </summary>
public sealed record GetJournal : IRequest<JournalView>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product, also for one of its lines.</summary>
    public string? ProductId { get; init; }

    /// <summary>The number of a major line of the product.</summary>
    public int? Major { get; init; }

    /// <summary>A minor line of the product.</summary>
    public string? LineId { get; init; }
}
