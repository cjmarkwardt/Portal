namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// An address a suite refuses to those with no role in it.
/// </summary>
public sealed record BannedAddress
{
    /// <summary>The address.</summary>
    public required string Address { get; init; }

    /// <summary>The banned account that used it.</summary>
    public required Person User { get; init; }
}
