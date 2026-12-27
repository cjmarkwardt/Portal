namespace Markwardt.Portal.Dev;

/// <summary>Where a suite is stored.</summary>
internal sealed record SuiteEntry
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Its folder.</summary>
    public string Location { get; set; } = "";
}
