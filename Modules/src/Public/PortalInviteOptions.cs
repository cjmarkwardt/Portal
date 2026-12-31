namespace Markwardt.Portal.Modules;

/// <summary>
/// What an invite link lets in.
/// </summary>
public sealed record PortalInviteOptions
{
    /// <summary>Gets how many may join by it, or <see langword="null" /> for any number.</summary>
    public int? Uses { get; init; }

    /// <summary>Gets when it stops working, or <see langword="null" /> for never.</summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>Gets a value the portal only hands back: anyone can sign up.</summary>
    public bool AllowsSignUp { get; init; }

    /// <summary>Gets the path within the module that whoever joins is sent to.</summary>
    public string ReturnPath { get; init; } = "/";
}
