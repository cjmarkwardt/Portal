namespace Markwardt.Portal.Dev;

/// <summary>A computer with the runner.</summary>
internal sealed record ComputerData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Whose.</summary>
    public string UserId { get; set; } = "";

    /// <summary>Its name.</summary>
    public string Name { get; set; } = "";

    /// <summary>linux or windows.</summary>
    public string Platform { get; set; } = "";

    /// <summary>The token's hash.</summary>
    public string TokenHash { get; set; } = "";

    /// <summary>Last asked for work.</summary>
    public DateTimeOffset? LastSeen { get; set; }

    /// <summary>Local engines can run.</summary>
    public bool IsIsolationReady { get; set; }

    /// <summary>What is missing.</summary>
    public string? IsolationProblem { get; set; }
}
