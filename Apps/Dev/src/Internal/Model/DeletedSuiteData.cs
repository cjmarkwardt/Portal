namespace Markwardt.Portal.Dev;

/// <summary>A deleted suite whose backups are kept a while longer.</summary>
internal sealed record DeletedSuiteData
{
    /// <summary>The suite's identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Its name.</summary>
    public string Name { get; set; } = "";

    /// <summary>When it was deleted.</summary>
    public DateTimeOffset Time { get; set; }
}
