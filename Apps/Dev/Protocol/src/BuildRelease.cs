namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Checks a line, lets the AI fix what fails, publishes, and summarizes; reported as events.
/// </summary>
public sealed record BuildRelease : IRequest<Done>
{
    /// <summary>The identifier.</summary>
    public required string JobId { get; init; }

    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Its name.</summary>
    public required string ProductName { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The version being made.</summary>
    public required string Version { get; init; }

    /// <summary>A commit to rebuild, without checking or fixing.</summary>
    public string? Commit { get; init; }

    /// <summary>What it is built against.</summary>
    public IReadOnlyList<ProductSource> Uses { get; init; } = [];

    /// <summary>The Setup script.</summary>
    public string? SetupScript { get; init; }

    /// <summary>The Check script.</summary>
    public string? CheckScript { get; init; }

    /// <summary>The Publish script.</summary>
    public string? PublishScript { get; init; }

    /// <summary>Variables for Check and Publish.</summary>
    public IReadOnlyDictionary<string, string>? Secrets { get; init; }

    /// <summary>The engine that fixes and summarizes.</summary>
    public EngineSpec? Engine { get; init; }

    /// <summary>The instructions for the AI.</summary>
    public string Instructions { get; init; } = "";

    /// <summary>The changes being released, to summarize.</summary>
    public IReadOnlyList<string> ChangeTitles { get; init; } = [];

    /// <summary>The folder on the server to put the release's files in.</summary>
    public required string OutputFolder { get; init; }

    /// <summary>Who is credited for fixes.</summary>
    public IReadOnlyList<Contributor> Credits { get; init; } = [];
}
