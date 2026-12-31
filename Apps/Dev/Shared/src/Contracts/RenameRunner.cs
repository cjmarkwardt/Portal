namespace Markwardt.Portal.Dev.Shared;

/// <summary>Gives one of the viewer's registered runners a name of their choosing, kept when it is registered again.</summary>
public sealed record RenameRunner : IRequest<Done>
{
    /// <summary>The runner.</summary>
    public required string RunnerId { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }
}
