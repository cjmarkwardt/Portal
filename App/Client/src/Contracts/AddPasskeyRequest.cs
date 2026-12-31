namespace Markwardt.Portal.Api;

/// <summary>
/// A passkey to add to the account.
/// </summary>
public sealed record AddPasskeyRequest
{
    /// <summary>Gets the answer.</summary>
    public required PasskeyAnswer Passkey { get; init; }

    /// <summary>Gets what to call it.</summary>
    public string Name { get; init; } = string.Empty;
}
