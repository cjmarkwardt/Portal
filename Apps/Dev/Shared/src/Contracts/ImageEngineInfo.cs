namespace Markwardt.Portal.Dev.Shared;

/// <summary>An image engine: OpenAI or a local image server, on a registered runner.</summary>
public sealed record ImageEngineInfo
{
    /// <summary>Its identifier, or empty for a new one.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Whether it is a local image server rather than OpenAI.</summary>
    public bool IsLocal { get; init; } = false;

    /// <summary>The address of the local image server.</summary>
    public string? Server { get; init; }

    /// <summary>The model for most images, or null for Automatic, which a local server has none of.</summary>
    public string? FastModel { get; init; }

    /// <summary>The model for images with fine detail, or null for Automatic, which a local server has none of.</summary>
    public string? StrongModel { get; init; }

    /// <summary>A new OpenAI API key, or null to leave it. Never given out.</summary>
    public string? ApiKey { get; init; }

    /// <summary>Whether a key is kept.</summary>
    public bool HasKey { get; init; } = false;

    /// <summary>The images per period its owner's work stops at.</summary>
    public int? LimitImages { get; init; }

    /// <summary>The images per period work for others stops at, or null for the same.</summary>
    public int? SharedImages { get; init; }

    /// <summary>The period of the limits.</summary>
    public int LimitPeriodHours { get; init; } = 24;

    /// <summary>The images made in the current period.</summary>
    public int Used { get; init; } = 0;

    /// <summary>The runner it is on.</summary>
    public string? RunnerName { get; init; }

    /// <summary>Whether its runner is there.</summary>
    public bool IsOnline { get; init; } = false;
}
