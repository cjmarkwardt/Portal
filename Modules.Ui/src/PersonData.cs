namespace Markwardt.Portal.Modules.Ui;

/// <summary>
/// An account as the portal shows it to others.
/// </summary>
internal sealed record PersonData
{
    /// <summary>Gets the identifier.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Gets the display name, which may be empty.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the version of the avatar, when one was uploaded.</summary>
    public string? Avatar { get; init; }

    /// <summary>Gets a value indicating whether it is verified.</summary>
    public bool IsVerified { get; init; }

    /// <summary>Gets a value indicating whether it is disabled.</summary>
    public bool IsDisabled { get; init; }

    /// <summary>Gets a value indicating whether whoever looks may give or remove the checkmark.</summary>
    public bool CanVerify { get; init; }

    /// <summary>Gets where a message to this account is written, when whoever looks can write one.</summary>
    public string? MessageUrl { get; init; }
}
