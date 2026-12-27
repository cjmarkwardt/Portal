namespace Markwardt.Portal.Dev;

/// <summary>A label.</summary>
internal sealed record LabelData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>A CSS color.</summary>
    public string Color { get; set; } = "";

    /// <summary>The product, or null.</summary>
    public string? ProductId { get; set; }
}
