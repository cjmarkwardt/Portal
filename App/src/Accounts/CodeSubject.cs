namespace Markwardt.Portal;

/// <summary>
/// What a code is about.
/// </summary>
internal sealed record CodeSubject
{
    /// <summary>Gets the account.</summary>
    public required string UserId { get; init; }

    /// <summary>Gets the address a change of address moves to.</summary>
    public string? Email { get; init; }

    /// <summary>Gets the sign-in the code has to be entered in, when it takes one.</summary>
    public string? Session { get; init; }
}
