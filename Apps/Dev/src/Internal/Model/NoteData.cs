namespace Markwardt.Portal.Dev;

/// <summary>A note of a journal. Which journal follows from what it names: a line, a major line, a product or else the suite.</summary>
internal sealed record NoteData
{
    /// <summary>The identifier, short as agents name notes by it, and unique in the suite.</summary>
    public required string Id { get; set; }

    /// <summary>The product, also for one of its lines.</summary>
    public string? ProductId { get; set; }

    /// <summary>The number of the major line.</summary>
    public int? Major { get; set; }

    /// <summary>The minor line.</summary>
    public string? LineId { get; set; }

    /// <summary>What it says, on one line.</summary>
    public string Text { get; set; } = "";

    /// <summary>What more there is to say.</summary>
    public string Details { get; set; } = "";

    /// <summary>Whether agents can neither edit nor remove it.</summary>
    public bool IsLocked { get; set; }

    /// <summary>When it was last written.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>Who last wrote it, or null for an agent.</summary>
    public string? AuthorId { get; set; }

    /// <summary>The change whose agent last wrote it, or null where none did for a change.</summary>
    public string? ChangeId { get; set; }

    /// <summary>What is known of that change once it is deleted.</summary>
    public NoteOriginData? Left { get; set; }

    /// <summary>The call of an agent that added it, which is carried out once however often it is sent.</summary>
    public string? CallId { get; set; }

    /// <summary>The journal it is in.</summary>
    [JsonIgnore]
    public JournalRef Journal => new(ProductId, Major, LineId);
}
