namespace Markwardt.Portal.Dev;

/// <summary>A banned address, of which only a hash is kept.</summary>
internal sealed record AddressBanData
{
    /// <summary>What names the entry to those who see it.</summary>
    public required string Id { get; set; }

    /// <summary>The banned account that used it.</summary>
    public string UserId { get; set; } = "";

    /// <summary>When that account last used it.</summary>
    public DateTimeOffset LastUsed { get; set; }

    /// <summary>When it was banned, from which it lifts by itself.</summary>
    public DateTimeOffset Banned { get; set; }
}
