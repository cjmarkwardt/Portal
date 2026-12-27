namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The copy of a change.
/// </summary>
internal sealed record ChangeCopy
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The product edited.</summary>
    public required string ProductId { get; init; }

    /// <summary>Its name, which is its folder.</summary>
    public required string Name { get; init; }

    /// <summary>The change's line.</summary>
    public required string LineId { get; init; }

    /// <summary>The folder of the copy, holding the product's folder.</summary>
    public required string Root { get; init; }

    /// <summary>The product's folder.</summary>
    public string Folder => $"{Root}/{Name}";
}
