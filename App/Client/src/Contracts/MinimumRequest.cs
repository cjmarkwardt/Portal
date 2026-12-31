namespace Markwardt.Portal.Api;

/// <summary>
/// The minimum free room of a Space.
/// </summary>
public sealed record MinimumRequest
{
    /// <summary>Gets it in gigabytes.</summary>
    public required int Gigabytes { get; init; }
}
