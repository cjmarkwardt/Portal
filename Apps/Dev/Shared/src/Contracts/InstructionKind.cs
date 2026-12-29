namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A kind of AI work that has instructions of its own.
/// </summary>
public enum InstructionKind
{
    /// <summary>Every prompt on a change, and all other work that writes code.</summary>
    Work,

    /// <summary>Merging a change into its line.</summary>
    Merge,

    /// <summary>Bringing a change up to date with its line.</summary>
    Update,

    /// <summary>Checking, fixing and summarizing a release.</summary>
    Release,

    /// <summary>Titling and labeling a change.</summary>
    Reports,
}
