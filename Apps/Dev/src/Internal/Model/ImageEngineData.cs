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

    /// <summary>Gets or sets the model it had while an agent could name another, only read to make both of it.</summary>
    public string? Model { get; set; }

    /// <summary>Gets or sets the model for most images, or null for OpenAI's newest Flare model.</summary>
    public string? FastModel { get; set; }

    /// <summary>Gets or sets the model for images with fine detail, or null for OpenAI's newest Sunburst model.</summary>
    public string? StrongModel { get; set; }

    /// <summary>Gets or sets the models OpenAI no longer offers that it named, until its owner is told.</summary>
    public List<string> GoneModels { get; set; } = [];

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

    /// <summary>Gets or sets a value indicating whether its owner has been told that it lacks its key or models.</summary>
    public bool IsOwnerTold { get; set; }

    /// <summary>Gets a value indicating whether it is a local server whose models are not both picked, which has no others to go by.</summary>
    [JsonIgnore]
    public bool LacksModels => IsLocal && (FastModel is null || StrongModel is null) && Model is null;

    /// <summary>Gets what it makes images with.</summary>
    [JsonIgnore]
    public ImageService Service => new() { IsLocal = IsLocal, Server = Server, FastModel = FastModel ?? Model, StrongModel = StrongModel ?? Model };
}
