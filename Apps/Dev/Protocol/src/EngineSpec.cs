namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The engine a job runs with.
/// </summary>
public sealed record EngineSpec
{
    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }

    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>Its API key, or null to use a sign-in.</summary>
    public string? ApiKey { get; init; }

    /// <summary>The sign-in it uses where no key is given, or null for the machine's own.</summary>
    public string? SignIn { get; init; }

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }

    /// <summary>The model.</summary>
    public string? Model { get; init; }

    /// <summary>The effort.</summary>
    public string? Effort { get; init; }
}
