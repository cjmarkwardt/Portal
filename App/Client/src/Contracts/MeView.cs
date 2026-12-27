namespace Markwardt.Portal.Api;

/// <summary>
/// Who is looking, and what every page needs.
/// </summary>
public sealed record MeView
{
    /// <summary>Gets a value indicating whether someone is signed in.</summary>
    public bool SignedIn { get; init; }

    /// <summary>Gets a value indicating whether this is local administration.</summary>
    public bool Local { get; init; }

    /// <summary>Gets the email.</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>Gets the name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the account is verified.</summary>
    public bool IsVerified { get; init; }

    /// <summary>Gets a value indicating whether it is an administrator.</summary>
    public bool IsAdmin { get; init; }

    /// <summary>Gets the names of the roles.</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];

    /// <summary>Gets a value indicating whether anyone may sign up.</summary>
    public bool SignUpOpen { get; init; }

    /// <summary>Gets the modules that may be opened.</summary>
    public IReadOnlyList<ModuleLink> Modules { get; init; } = [];

    /// <summary>Gets how many accounts wait for approval.</summary>
    public int Waiting { get; init; }

    /// <summary>Gets the shortest password.</summary>
    public int MinimumPassword { get; init; }
}
