namespace Markwardt.Portal.Dev;

/// <summary>A state of files a caller may see.</summary>
internal sealed record Browsed
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The state.</summary>
    public required TreeRef Tree { get; init; }

    /// <summary>A name for a download of it.</summary>
    public required string Name { get; init; }
}
