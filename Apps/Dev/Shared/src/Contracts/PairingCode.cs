namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A code that registers the runner of the computer it is handed to under the account that asked for it.
/// </summary>
public sealed record PairingCode
{
    /// <summary>The code, good once and for a few minutes.</summary>
    public required string Code { get; init; }
}
