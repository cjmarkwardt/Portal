namespace Markwardt.Portal.Dev;

/// <summary>A change to a stored document.</summary>
internal sealed record DocumentWrite
{
    /// <summary>The kind.</summary>
    public required string Kind { get; init; }

    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The new content, or null to delete.</summary>
    public string? Json { get; init; }

    /// <summary>The content stored until now, or null for a new one.</summary>
    public string? Before { get; init; }

    /// <summary>The document, as it was where it is deleted.</summary>
    public object? Item { get; init; }
}
