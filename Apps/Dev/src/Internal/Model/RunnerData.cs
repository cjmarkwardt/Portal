namespace Markwardt.Portal.Dev;

/// <summary>A runner registered to an account. One computer may hold several, one for each account.</summary>
internal sealed record RunnerData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Whose.</summary>
    public string UserId { get; set; } = "";

    /// <summary>What the computer calls itself.</summary>
    public string MachineId { get; set; } = "";

    /// <summary>The computer's name.</summary>
    public string Name { get; set; } = "";

    /// <summary>linux or windows.</summary>
    public string Platform { get; set; } = "";

    /// <summary>The token's hash.</summary>
    public string TokenHash { get; set; } = "";

    /// <summary>About when it was last there, saved only now and then so that an idle runner changes nothing.</summary>
    public DateTimeOffset? LastSeen { get; set; }

    /// <summary>Local engines can run.</summary>
    public bool IsIsolationReady { get; set; }

    /// <summary>What is missing.</summary>
    public string? IsolationProblem { get; set; }

    /// <summary>Whether it was unregistered and is still to be told so.</summary>
    public bool IsRemoved { get; set; }

    /// <summary>The jobs it took and has not ended, so that nothing else has to be looked through.</summary>
    public List<TakenData> Taken { get; set; } = [];
}
