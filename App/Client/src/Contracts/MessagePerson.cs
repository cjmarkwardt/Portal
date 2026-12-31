namespace Markwardt.Portal.Api;

/// <summary>
/// An account as the Messages page shows it.
/// </summary>
public sealed record MessagePerson
{
    /// <summary>Gets the identifier of the account.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the display name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the version of the avatar, when one was uploaded.</summary>
    public string? Avatar { get; init; }

    /// <summary>Gets a value indicating whether the account is verified.</summary>
    public bool IsVerified { get; init; }

    /// <summary>Gets a value indicating whether the viewer saved it as a contact.</summary>
    public bool IsContact { get; init; }

    /// <summary>Gets a value indicating whether the account is gone.</summary>
    public bool IsDeleted { get; init; }
}
