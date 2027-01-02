namespace Markwardt.Portal.Dev.Shared;

/// <summary>What an address names.</summary>
public enum AddressKind
{
    /// <summary>A suite.</summary>
    Suite,

    /// <summary>A product.</summary>
    Product,

    /// <summary>A line.</summary>
    Line,

    /// <summary>A change.</summary>
    Change,

    /// <summary>A release.</summary>
    Release,

    /// <summary>A mission.</summary>
    Cycle,

    /// <summary>A product's git address, which a browser shows the product's front page at; the id is the product's.</summary>
    Git,
}
