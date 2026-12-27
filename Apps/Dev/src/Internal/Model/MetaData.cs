namespace Markwardt.Portal.Dev;

/// <summary>What is kept for all of Dev.</summary>
internal sealed record MetaData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Settings.</summary>
    public DevSettings Settings { get; set; } = new();

    /// <summary>The private key of push messages.</summary>
    public string VapidKey { get; set; } = "";

    /// <summary>The last handled event.</summary>
    public long EventsAfter { get; set; }

    /// <summary>The order of the last queued request.</summary>
    public long NextOrder { get; set; }
}
