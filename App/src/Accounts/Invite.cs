namespace Markwardt.Portal;

/// <summary>
/// An invite link a module asked for. Earlier portals also had their administrators', which no longer work.
/// </summary>
internal sealed record Invite
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the secret part of the link.</summary>
    public required string Code { get; init; }

    /// <summary>Gets the module that asked for it, or <see langword="null" /> for one an earlier portal's administrator made.</summary>
    public string? AppId { get; init; }

    /// <summary>Gets how many may join by it in all, or <see langword="null" /> for any number.</summary>
    public int? Uses { get; init; }

    /// <summary>Gets how many have.</summary>
    public int Used { get; init; }

    /// <summary>Gets when it stops working.</summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>Gets what the module said of new accounts, which anyone can make whatever it said.</summary>
    public bool AllowsSignUp { get; init; }

    /// <summary>Gets the path within the module that whoever joins is sent to.</summary>
    public string ReturnPath { get; init; } = "/";

    /// <summary>Gets a value indicating whether it was taken back.</summary>
    public bool IsRevoked { get; init; }

    /// <summary>Gets when it was made.</summary>
    public DateTimeOffset Created { get; init; }

    /// <summary>Gets how many more may join, or <see langword="null" /> for any number.</summary>
    public int? UsesLeft => Uses is { } uses ? Math.Max(0, uses - Used) : null;

    /// <summary>Tells whether another may join by it.</summary>
    public bool IsUsable(DateTimeOffset now)
        => !IsRevoked && UsesLeft != 0 && (Expires is not { } expires || expires > now);
}
