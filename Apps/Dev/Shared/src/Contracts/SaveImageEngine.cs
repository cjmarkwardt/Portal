namespace Markwardt.Portal.Dev.Shared;

/// <summary>Adds or changes an image engine on a registered runner.</summary>
public sealed record SaveImageEngine : IRequest<IdResult>
{
    /// <summary>The runner.</summary>
    public required string RunnerId { get; init; }

    /// <summary>The image engine.</summary>
    public required ImageEngineInfo Engine { get; init; }
}
