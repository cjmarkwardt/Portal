namespace Markwardt.Portal.Dev;

/// <summary>A line.</summary>
internal sealed record LineData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The product.</summary>
    public string ProductId { get; set; } = "";

    /// <summary>Major number.</summary>
    public int? Major { get; set; }

    /// <summary>Minor number.</summary>
    public int? Minor { get; set; }

    /// <summary>Retired or active.</summary>
    public LifeState State { get; set; }

    /// <summary>Lines of other products used.</summary>
    public List<string> Uses { get; set; } = [];

    /// <summary>The line it was made from.</summary>
    public string? FromLineId { get; set; }

    /// <summary>When.</summary>
    public DateTimeOffset Created { get; set; }
}
