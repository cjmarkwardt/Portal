namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Something Dev asks of a runner and waits for.
/// </summary>
public sealed record RunnerQuery
{
    /// <summary>The question.</summary>
    public required string Id { get; init; }

    /// <summary>What is asked.</summary>
    public required RunnerQueryKind Kind { get; init; }

    /// <summary>What a problem calls the computer.</summary>
    public required string Place { get; init; }

    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>The engine asked about.</summary>
    public string? EngineId { get; init; }

    /// <summary>Its sign-in.</summary>
    public string? SignInId { get; init; }

    /// <summary>A key: one to keep, empty to remove it, or one to ask with; null for the one kept.</summary>
    public string? ApiKey { get; init; }

    /// <summary>The address of a proxy or router that requests go to instead of the provider, or null for the provider itself.</summary>
    public string? Address { get; init; }

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }

    /// <summary>Whether that server takes one prompt at a time.</summary>
    public bool IsOnePromptAtATime { get; init; } = true;

    /// <summary>How many tokens of a conversation its models take, or null for what the server says.</summary>
    public int? ContextTokens { get; init; }

    /// <summary>The step of a sign-in.</summary>
    public ProviderAction Action { get; init; } = ProviderAction.Check;

    /// <summary>The code of a sign-in.</summary>
    public string? Code { get; init; }

    /// <summary>What to ask, or the image to make.</summary>
    public string? Prompt { get; init; }

    /// <summary>The instructions of a question.</summary>
    public string? Instructions { get; init; }

    /// <summary>Whether a question may use the web.</summary>
    public bool AllowsWeb { get; init; } = false;

    /// <summary>The model to use.</summary>
    public string? Model { get; init; }

    /// <summary>The effort to use.</summary>
    public string? Effort { get; init; }

    /// <summary>The image to make.</summary>
    public ImageRequest? Image { get; init; }

    /// <summary>The job it is for, by which its files are fetched and sent.</summary>
    public string? ImageJobId { get; init; }

    /// <summary>What an image engine makes images with.</summary>
    public ImageService? ImageService { get; init; }

    /// <summary>The shape of a question's answer, or null for plain text.</summary>
    public AnswerShape? Shape { get; init; }
}
