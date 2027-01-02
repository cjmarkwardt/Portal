namespace Markwardt.Portal.Dev.Shared;

/// <summary>What a product's git address shows in a browser.</summary>
public sealed record FrontView
{
    /// <summary>Gets the product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Gets the product's suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>Gets the product's name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the address of the product's page within Dev.</summary>
    public required string ProductAddress { get; init; }

    /// <summary>Gets a value indicating whether the product is retired.</summary>
    public bool IsRetired { get; init; } = false;

    /// <summary>Gets a value indicating whether the viewer sees the files.</summary>
    public bool HasSource { get; init; } = false;

    /// <summary>Gets what git clones, when the viewer sees the files.</summary>
    public string? CloneUrl { get; init; }

    /// <summary>Gets a value indicating whether git asks for a token.</summary>
    public bool NeedsToken { get; init; } = false;

    /// <summary>Gets the lines that are not retired, newest first: a clone checks the first out.</summary>
    public IReadOnlyList<FrontLine> Lines { get; init; } = [];
}
