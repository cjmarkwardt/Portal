namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Tries a failed import again.
/// </summary>
public sealed record RetryProductImport : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product whose import failed.</summary>
    public required string ProductId { get; init; }

    /// <summary>Where its files come from now.</summary>
    public required ImportSource Import { get; init; }
}
