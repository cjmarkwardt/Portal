namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Records the commit of its line a change starts from, as its branch. A change with a copy has one already.
/// </summary>
public sealed record PinChange : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Whether one recorded before is replaced, as when the line was chosen anew.</summary>
    public bool Moves { get; init; } = false;
}
