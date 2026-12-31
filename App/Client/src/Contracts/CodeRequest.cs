namespace Markwardt.Portal.Api;

/// <summary>
/// A mailed code that was entered.
/// </summary>
public sealed record CodeRequest
{
    /// <summary>Gets the code.</summary>
    public required string Code { get; init; }
}
