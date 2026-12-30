namespace Markwardt.Portal.Dev;

/// <summary>OpenAI or a local image server, on a runner of the person it belongs to.</summary>
internal sealed record ImageEngineData
{
    /// <summary>Gets or sets its identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Gets or sets whose it is.</summary>
    public string OwnerId { get; set; } = "";

    /// <summary>Gets or sets the registered runner it is on.</summary>
    public string ComputerId { get; set; } = "";

    /// <summary>Gets or sets a value indicating whether it is a local image server rather than OpenAI.</summary>
    public bool IsLocal { get; set; }

    /// <summary>Gets or sets the address of the local server.</summary>
    public string? Server { get; set; }

    /// <summary>Gets or sets the model it uses where a level names none, or null for the default.</summary>
    public string? Model { get; set; }

    /// <summary>Gets or sets a value indicating whether its runner keeps a key for it.</summary>
    public bool HasKey { get; set; }

    /// <summary>Gets or sets a value indicating whether its runner says it lacks its key.</summary>
    public bool IsUnready { get; set; }

    /// <summary>Gets or sets the images per period its owner's work stops at.</summary>
    public int? LimitImages { get; set; }

    /// <summary>Gets or sets the images per period work for others stops at, or null for the same.</summary>
    public int? SharedImages { get; set; }

    /// <summary>Gets or sets the period of the limits.</summary>
    public int LimitPeriodHours { get; set; } = 24;

    /// <summary>Gets or sets the images recently made, each as that many tokens.</summary>
    public List<TokenUse> Uses { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether its owner has been told that it is signed out or lacks its key.</summary>
    public bool IsOwnerTold { get; set; }
}
