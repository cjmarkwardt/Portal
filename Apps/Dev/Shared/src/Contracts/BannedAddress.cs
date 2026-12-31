namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// An address a suite refuses to those with no role in it. Only a hash of it is kept, so it is never shown.
/// </summary>
public sealed record BannedAddress
{
    /// <summary>What names this entry, which is not the address.</summary>
    public required string Id { get; init; }

    /// <summary>The banned account that used it.</summary>
    public required Person User { get; init; }

    /// <summary>When the account last used it.</summary>
    public required DateTimeOffset LastUsed { get; init; }
}
