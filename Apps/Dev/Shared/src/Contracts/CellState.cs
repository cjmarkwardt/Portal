namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A cell of a permission table.
/// </summary>
public enum CellState
{
    /// <summary>Not ticked, in the suite's table.</summary>
    Unticked,

    /// <summary>Ticked, in the suite's table.</summary>
    Ticked,

    /// <summary>Takes the suite's value, in a product's table.</summary>
    Inherit,

    /// <summary>Enabled by the product's table.</summary>
    Enabled,

    /// <summary>Disabled by the product's table.</summary>
    Disabled
}
