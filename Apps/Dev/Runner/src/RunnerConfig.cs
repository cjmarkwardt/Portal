namespace Markwardt.Portal.Dev.Runner;

/// <summary>What the runner is set up with.</summary>
internal sealed record RunnerConfig
{
    /// <summary>The address of Dev, whose pages alone may ask anything of this runner.</summary>
    public required string Url { get; init; }

    /// <summary>What this computer is called when registered, the same for every account.</summary>
    public string MachineId { get; init; } = string.Empty;

    /// <summary>The accounts it is registered to, one registration each.</summary>
    public IReadOnlyList<Registration> Registrations { get; init; } = [];

    /// <summary>How much of the computer local engines may use.</summary>
    public RunnerLimits Limits { get; init; } = new();
}

/// <summary>A registration to an account.</summary>
internal sealed record Registration
{
    /// <summary>The runner as the account knows it.</summary>
    public required string Id { get; init; }

    /// <summary>Signs the registration's requests in.</summary>
    public required string Token { get; init; }
}
