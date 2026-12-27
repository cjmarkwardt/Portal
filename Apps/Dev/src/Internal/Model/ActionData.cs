namespace Markwardt.Portal.Dev;

/// <summary>An action.</summary>
internal sealed record ActionData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The script's path.</summary>
    public string Script { get; set; } = "";

    /// <summary>What it is for.</summary>
    public ActionKind Kind { get; set; }

    /// <summary>Whether it runs on the server.</summary>
    public bool IsRemote { get; set; }
}
