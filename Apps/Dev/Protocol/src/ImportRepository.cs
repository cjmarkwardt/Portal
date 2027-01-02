namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Makes a product's repository from the files of a git repository elsewhere, keeping nothing that says which.
/// It is answered once the repository is there, and leaves nothing of it behind when it fails or is cancelled.
/// </summary>
public sealed record ImportRepository : IRequest<ImportResult>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The first line.</summary>
    public required string LineId { get; init; }

    /// <summary>The https address of the repository, without a user name or token in it.</summary>
    public required string Url { get; init; }

    /// <summary>The branch, or empty for the repository's default.</summary>
    public string Branch { get; init; } = "";

    /// <summary>The user name the token goes with, or empty.</summary>
    public string UserName { get; init; } = "";

    /// <summary>The access token, or empty for a repository anyone may read.</summary>
    public string Token { get; init; } = "";

    /// <summary>
    /// What the large files fetched are kept under when the import fails, for another with the same to go on from, or
    /// null to keep none.
    /// </summary>
    public string? FetchedId { get; init; }
}
