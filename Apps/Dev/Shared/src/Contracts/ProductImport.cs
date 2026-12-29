namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A product being imported, or one whose import failed, which is not there yet.
/// </summary>
public sealed record ProductImport
{
    /// <summary>The identifier the product will have.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Why the import failed; null while it is under way.</summary>
    public string? Problem { get; init; }

    /// <summary>The address it is imported from.</summary>
    public string Url { get; init; } = "";

    /// <summary>The branch imported, or empty.</summary>
    public string Branch { get; init; } = "";

    /// <summary>The user name the token goes with, or empty.</summary>
    public string UserName { get; init; } = "";
}
