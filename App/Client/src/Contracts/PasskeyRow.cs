namespace Markwardt.Portal.Api;

/// <summary>
/// A passkey of the account.
/// </summary>
public sealed record PasskeyRow
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets when it was added.</summary>
    public required DateTimeOffset Created { get; init; }
}
