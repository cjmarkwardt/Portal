namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Git LFS content to download.
/// </summary>
internal sealed record LfsDownload
{
    /// <summary>The repository it belongs to.</summary>
    public required Uri Repository { get; init; }

    /// <summary>Where its Git LFS server is.</summary>
    public required Uri Endpoint { get; init; }

    /// <summary>The objects.</summary>
    public required IReadOnlyList<LfsObject> Objects { get; init; }

    /// <summary>The folder to put them in.</summary>
    public required string Folder { get; init; }

    /// <summary>The name that goes with the token.</summary>
    public string UserName { get; init; } = "";

    /// <summary>The access token, or nothing.</summary>
    public string Token { get; init; } = "";
}
