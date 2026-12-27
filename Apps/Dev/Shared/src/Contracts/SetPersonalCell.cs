namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Lets a role use a local engine, or not.
/// </summary>
public sealed record SetPersonalCell : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }

    /// <summary>The role.</summary>
    public required string RoleId { get; init; }

    /// <summary>Whether it may.</summary>
    public required bool Ticked { get; init; }
}
