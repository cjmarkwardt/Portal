namespace Markwardt.Portal.Dev.Shared;

/// <summary>A helper that the AI of a job may hand tasks to, with the engine of the same runner it runs on.</summary>
public sealed record JobHelper
{
    /// <summary>What the AI names it by, unique within the job: letters, digits, hyphens and underscores.</summary>
    public required string Name { get; init; }

    /// <summary>What to use it for.</summary>
    public required string Purpose { get; init; }

    /// <summary>claude, codex, copilot or local.</summary>
    public required string Provider { get; init; }

    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }

    /// <summary>The sign-in of the engine.</summary>
    public string? SignInId { get; init; }

    /// <summary>The address its provider is reached at, or null for the provider's own.</summary>
    public string? Address { get; init; }

    /// <summary>The services linked to its account that the helper may use.</summary>
    public IReadOnlyList<string> Connectors { get; init; } = [];

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }

    /// <summary>Whether that server takes one prompt at a time.</summary>
    public bool IsOnePromptAtATime { get; init; } = true;

    /// <summary>The context of a local model in tokens, or null for what its server says.</summary>
    public int? ContextTokens { get; init; }

    /// <summary>The model.</summary>
    public string? Model { get; init; }

    /// <summary>The effort.</summary>
    public string? Effort { get; init; }
}
