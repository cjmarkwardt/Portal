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

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }

    /// <summary>The step of a sign-in.</summary>
    public ProviderAction Action { get; init; } = ProviderAction.Check;

    /// <summary>The code of a sign-in.</summary>
    public string? Code { get; init; }
}
