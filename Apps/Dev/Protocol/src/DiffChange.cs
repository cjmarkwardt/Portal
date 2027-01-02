namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The files a change altered, up to its checkpoint.
/// </summary>
public sealed record DiffChange : IRequest<ChangedFiles>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Its line.</summary>
    public required string LineId { get; init; }

    /// <summary>The version already known, which is only said to be the same where it is.</summary>
    public string? Known { get; init; }
}
