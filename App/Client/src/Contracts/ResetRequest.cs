namespace Markwardt.Portal.Api;

/// <summary>
/// A new password for one who forgot theirs, with the code mailed to them.
/// </summary>
public sealed record ResetRequest
{
    /// <summary>Gets the code.</summary>
    public required string Code { get; init; }

    /// <summary>Gets the new password.</summary>
    public required string Password { get; init; }

    /// <summary>Gets the new password once more.</summary>
    public required string Again { get; init; }
}
