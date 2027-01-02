namespace Markwardt.Portal.Dev;

/// <summary>A level of an agent from when agents had them, only read to make an agent of it.</summary>
internal sealed record LevelData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The groups, in order.</summary>
    public IReadOnlyList<IReadOnlyList<LevelTarget>> Groups { get; init; } = [];

    /// <summary>The image engine.</summary>
    public string? ImageEngineId { get; init; }

    /// <summary>The image model.</summary>
    public string? ImageModel { get; init; }

    /// <summary>The image quality.</summary>
    public string? ImageQuality { get; init; }

    /// <summary>How many pieces of work could run at once through it.</summary>
    public int? MaxSessions { get; init; }
}
