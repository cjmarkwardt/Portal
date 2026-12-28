namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A line instructions can be switched on.
/// </summary>
public sealed record InstructionLine
{
    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Product and line.</summary>
    public required string Name { get; init; }

    /// <summary>The line's address.</summary>
    public required string Address { get; init; }

    /// <summary>The major number.</summary>
    public int? Major { get; init; }

    /// <summary>Whether the viewer may switch instructions there.</summary>
    public bool CanSwitch { get; init; } = false;
}
