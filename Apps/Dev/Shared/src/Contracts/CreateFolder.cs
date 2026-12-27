namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Makes a folder on the server's computer, while choosing one. The result is its path.
/// </summary>
public sealed record CreateFolder : IRequest<TextResult>
{
    /// <summary>The folder it goes in.</summary>
    public required string Parent { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }
}
