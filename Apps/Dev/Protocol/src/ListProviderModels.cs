namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The models a provider offers where the worker runs.
/// </summary>
public sealed record ListProviderModels : IRequest<ModelList>
{
    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>A key.</summary>
    public string? ApiKey { get; init; }

    /// <summary>The sign-in used where no key is given, or null for the machine's own.</summary>
    public string? SignIn { get; init; }

    /// <summary>The address of a proxy or router that requests go to instead of the provider, or null for the provider itself.</summary>
    public string? Address { get; init; }

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }

    /// <summary>The command that starts that server when it does not answer, or null for none.</summary>
    public string? ServerCommand { get; init; }

    /// <summary>What a problem calls the machine the worker runs on.</summary>
    public string Place { get; init; } = "the server";
}
