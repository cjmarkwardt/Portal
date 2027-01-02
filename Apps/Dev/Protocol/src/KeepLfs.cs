namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Moves a file that arrived into a product's repository as the content of files it keeps by pointer.
/// </summary>
public sealed record KeepLfs : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The content, which is what it is checked against.</summary>
    public required LfsFile Content { get; init; }

    /// <summary>The file on the server, which is gone afterwards.</summary>
    public required string File { get; init; }
}
