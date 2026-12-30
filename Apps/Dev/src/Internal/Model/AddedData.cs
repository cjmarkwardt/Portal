namespace Markwardt.Portal.Dev;

/// <summary>How a personal agent added to a suite is shared there.</summary>
internal sealed record AddedData
{
    /// <summary>Gets or sets a value indicating whether others may pick it.</summary>
    public bool IsShared { get; set; }

    /// <summary>Gets or sets a value indicating whether others may use its owner's changes on it.</summary>
    public bool OthersCanUse { get; set; } = true;
}
