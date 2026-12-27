namespace Markwardt.Portal.Api;

/// <summary>
/// Why a request was refused.
/// </summary>
public sealed record Failure
{
    /// <summary>Gets the reason.</summary>
    public required string Error { get; init; }
}
