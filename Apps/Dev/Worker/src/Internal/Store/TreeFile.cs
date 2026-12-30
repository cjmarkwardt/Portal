namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A file to put into a state.
/// </summary>
internal sealed record TreeFile
{
    /// <summary>Its path in the product.</summary>
    public required string Path { get; init; }

    /// <summary>The file of this computer with its content.</summary>
    public string Source { get; init; } = "";

    /// <summary>Whether it can be run.</summary>
    public bool IsExecutable { get; init; } = false;

    /// <summary>Where it leads, when it is a link.</summary>
    public string? LinkTarget { get; init; }
}
