namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Makes a line, or a change's copy, hold exactly the files of a folder, making the repository when there is none.
/// A runner brings a change to its own computer this way, keeping the conversation it has there.
/// </summary>
public sealed record ImportFolder : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The change whose copy gets the files, or null for the line itself.</summary>
    public string? ChangeId { get; init; }

    /// <summary>The folder with the files.</summary>
    public required string Folder { get; init; }

    /// <summary>The name files were kept under that a new copy of the change starts from.</summary>
    public string? StartFrom { get; init; }
}
