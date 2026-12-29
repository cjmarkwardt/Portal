namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The instructions of a suite or of a product.
/// </summary>
public sealed record InstructionsView
{
    /// <summary>The text of each kind that has one.</summary>
    public IReadOnlyDictionary<InstructionKind, string> Texts { get; init; } = new Dictionary<InstructionKind, string>();

    /// <summary>What the suite says, which a product's own are added to, when a product was asked for.</summary>
    public IReadOnlyDictionary<InstructionKind, string> Suite { get; init; } = new Dictionary<InstructionKind, string>();

    /// <summary>Whether the viewer may edit the texts.</summary>
    public bool CanEdit { get; init; } = false;
}
