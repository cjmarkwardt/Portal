namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Checks a line, or what the AI has fixed of it, and publishes; reported as events. A failed check is said to be one the AI can fix.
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

    /// <summary>The folder its files are in, or empty where that is its name.</summary>
    public string ProductFolder { get; init; } = "";

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The version being made.</summary>
    public required string Version { get; init; }

    /// <summary>A commit to rebuild, without checking or fixing.</summary>
    public string? Commit { get; init; }

    /// <summary>What it is built against.</summary>
    public IReadOnlyList<ProductSource> Uses { get; init; } = [];

    /// <summary>Variables for Check and Publish.</summary>
    public IReadOnlyDictionary<string, string>? Secrets { get; init; }

    /// <summary>The commit of what the AI has fixed, to check in place of the line, which moves to it once it passes.</summary>
    public string? Fixed { get; init; }

    /// <summary>The change the fixes were made in.</summary>
    public string? FixChangeId { get; init; }

    /// <summary>The commit of the line the fixes started from.</summary>
    public string? Head { get; init; }

    /// <summary>What the AI said of its fixes.</summary>
    public string Said { get; init; } = "";

    /// <summary>The folder on the server to put the release's files in.</summary>
    public required string OutputFolder { get; init; }

    /// <summary>Who is credited for fixes.</summary>
    public IReadOnlyList<Contributor> Credits { get; init; } = [];
}
