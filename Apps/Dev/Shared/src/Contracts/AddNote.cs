namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds a note to the journal of a minor line, a major line, a product or a suite: the narrowest that is named.
/// </summary>
public sealed record AddNote : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product, also for one of its lines.</summary>
    public string? ProductId { get; init; }

    /// <summary>The number of a major line of the product.</summary>
    public int? Major { get; init; }

    /// <summary>A minor line of the product.</summary>
    public string? LineId { get; init; }

    /// <summary>What it says.</summary>
    public required string Text { get; init; }

    /// <summary>What more there is to say.</summary>
    public string Details { get; init; } = "";
}
