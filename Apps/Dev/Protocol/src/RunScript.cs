namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Runs a custom action in isolation; reported as events.
/// </summary>
public sealed record RunScript : IRequest<Done>
{
    /// <summary>The identifier.</summary>
    public required string JobId { get; init; }

    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required ProductSource Product { get; init; }

    /// <summary>What to run on.</summary>
    public required TreeRef Tree { get; init; }

    /// <summary>What it uses.</summary>
    public IReadOnlyList<ProductSource> Uses { get; init; } = [];

    /// <summary>The script.</summary>
    public required string Script { get; init; }

    /// <summary>The Setup script.</summary>
    public string? SetupScript { get; init; }

    /// <summary>The line's name.</summary>
    public required string LineName { get; init; }

    /// <summary>The release's version.</summary>
    public string? Version { get; init; }

    /// <summary>Variables.</summary>
    public IReadOnlyDictionary<string, string>? Secrets { get; init; }

    /// <summary>The folder on the server for files the script hands back.</summary>
    public required string OutputFolder { get; init; }
}
