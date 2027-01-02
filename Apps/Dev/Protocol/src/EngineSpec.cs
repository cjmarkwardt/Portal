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

    /// <summary>The address of a proxy or router that requests go to instead of the provider, or null for the provider itself.</summary>
    public string? Address { get; init; }

    /// <summary>The identifiers of the account's linked services the AI may use, which then needs no permission.</summary>
    public IReadOnlyList<string> Connectors { get; init; } = [];

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }

    /// <summary>The command that starts that server when it does not answer, or null for none.</summary>
    public string? ServerCommand { get; init; }

    /// <summary>How many tokens of a conversation its models take, or null for what the server says.</summary>
    public int? ContextTokens { get; init; }

    /// <summary>Whether a model server takes one prompt at a time, for all engines so held.</summary>
    public bool IsOnePromptAtATime { get; init; } = true;

    /// <summary>The model, by name or a general choice.</summary>
    public string? Model { get; init; }

    /// <summary>The effort, by name or a general choice.</summary>
    public string? Effort { get; init; }
}
