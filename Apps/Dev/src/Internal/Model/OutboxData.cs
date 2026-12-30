namespace Markwardt.Portal.Dev;

/// <summary>A request waiting to be sent to the worker.</summary>
internal sealed record OutboxData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The order.</summary>
    public long Order { get; set; }

    /// <summary>The request type.</summary>
    public string Type { get; set; } = "";

    /// <summary>The request.</summary>
    public string Json { get; set; } = "";

    /// <summary>The job it starts.</summary>
    public string? JobId { get; set; }
}
