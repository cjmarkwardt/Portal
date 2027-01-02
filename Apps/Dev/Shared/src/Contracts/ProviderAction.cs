namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What to do with a provider on the server.
/// </summary>
public enum ProviderAction
{
    /// <summary>Only say how the providers are.</summary>
    Check,

    /// <summary>Install its tool, or update the one there is.</summary>
    Install,

    /// <summary>Start signing in a subscription.</summary>
    SignIn,

    /// <summary>Give the sign-in the code its page showed.</summary>
    SendCode,

    /// <summary>Give the sign-in up.</summary>
    Cancel,

    /// <summary>Sign out.</summary>
    SignOut,

    /// <summary>Remove a sign-in that no engine uses any more.</summary>
    Forget
}
