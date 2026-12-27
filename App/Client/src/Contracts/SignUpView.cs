namespace Markwardt.Portal.Api;

/// <summary>
/// Who may make their own account.
/// </summary>
public sealed record SignUpView
{
    /// <summary>Gets a value indicating whether anyone may sign up.</summary>
    public bool IsOpen { get; init; }

    /// <summary>Gets a value indicating whether those accounts wait for approval.</summary>
    public bool NeedsApproval { get; init; }
}
