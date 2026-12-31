namespace Markwardt.Portal;

/// <summary>
/// An account as others see it: never its email address.
/// </summary>
internal sealed record PersonView
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the display name, which may be empty.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the version of the avatar, when one was uploaded.</summary>
    public string? Avatar { get; init; }

    /// <summary>Gets a value indicating whether it is verified.</summary>
    public bool IsVerified { get; init; }

    /// <summary>Gets a value indicating whether it is disabled.</summary>
    public bool IsDisabled { get; init; }

    /// <summary>Gets a value indicating whether whoever asks may give or remove the checkmark.</summary>
    public bool CanVerify { get; init; }

    /// <summary>Gets where a message to this account is written, when whoever asks can write one.</summary>
    public string? MessageUrl { get; init; }
}
