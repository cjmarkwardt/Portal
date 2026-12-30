namespace Markwardt.Portal.Dev.Shared;

/// <summary>Sets the default agent and level of a suite or a product.</summary>
public sealed record SaveDefaultAgent : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product, or null for the suite's.</summary>
    public string? ProductId { get; init; }

    /// <summary>The default, or null for none.</summary>
    public AgentPick? Pick { get; init; }
}
