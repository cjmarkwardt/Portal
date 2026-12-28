namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Changes a suite's URL ID, which answers its new address.
/// </summary>
public sealed record SetSuiteUrlId : IRequest<TextResult>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The wanted identifier, or empty for a generated one.</summary>
    public required string UrlId { get; init; }
}
