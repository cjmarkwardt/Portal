namespace Markwardt.Portal.Dev.Shared;

/// <summary>An engine or image engine of an account on a runner, which the runner keeps the key and sign-in of.</summary>
public sealed record RunnerAccount
{
    /// <summary>Its identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Who provides the AI, or nothing for an image engine.</summary>
    public ProviderKind? Provider { get; init; }

    /// <summary>The sign-in it uses, when it uses a subscription.</summary>
    public string? SignInId { get; init; }

    /// <summary>Whether it takes an API key.</summary>
    public bool UsesKey { get; init; }

    /// <summary>The address of its local model server.</summary>
    public string? Server { get; init; }
}
