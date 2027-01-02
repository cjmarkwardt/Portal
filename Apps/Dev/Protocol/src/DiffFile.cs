namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What a change altered in one file.
/// </summary>
public sealed record DiffFile : IRequest<FileDiff>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Its line.</summary>
    public required string LineId { get; init; }

    /// <summary>The file.</summary>
    public required string Path { get; init; }
}
