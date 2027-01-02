namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Reads a part of a pack a runner's worker made, or of a content it keeps. Posted to
/// <see cref="WorkerEnvironment.Part" /> as JSON and answered with the bytes.
/// </summary>
public sealed record ReadPart
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product whose content is read, or null for a pack.</summary>
    public string? ProductId { get; init; }

    /// <summary>The change whose pack is read, or null for a content.</summary>
    public string? ChangeId { get; init; }

    /// <summary>The commit packed, or the content's checksum.</summary>
    public required string Id { get; init; }

    /// <summary>Where the part starts.</summary>
    public required long Offset { get; init; }

    /// <summary>Its bytes.</summary>
    public required int Length { get; init; }
}
