namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// How a provider is on the server.
/// </summary>
public sealed record ProviderState
{
    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>Whether its tool is installed.</summary>
    public bool IsInstalled { get; init; } = false;

    /// <summary>The version of its tool, as far as it is known.</summary>
    public string? Version { get; init; }

    /// <summary>Whether its tool is too old to be used.</summary>
    public bool IsOutdated { get; init; } = false;

    /// <summary>Whether its tool has to be installed or updated before it can be used.</summary>
    [JsonIgnore]
    public bool NeedsTool => !IsInstalling && (!IsInstalled || IsOutdated);

    /// <summary>Whether it is being installed or updated.</summary>
    public bool IsInstalling { get; init; } = false;

    /// <summary>Whether it is signed in.</summary>
    public bool IsSignedIn { get; init; } = false;

    /// <summary>Whether it could not be told whether it is signed in.</summary>
    public bool IsUnknown { get; init; } = false;

    /// <summary>Who is signed in, as far as the tool says.</summary>
    public string? Account { get; init; }

    /// <summary>The page of a sign-in under way, or null when none is.</summary>
    public string? SignInUrl { get; init; }

    /// <summary>The one-time code to type on that page, or null when it asks for none.</summary>
    public string? SignInCode { get; init; }

    /// <summary>Whether the page gives a code that the sign-in waits for.</summary>
    public bool NeedsCode { get; init; } = false;

    /// <summary>Why the last step failed, or null.</summary>
    public string? Problem { get; init; }
}
