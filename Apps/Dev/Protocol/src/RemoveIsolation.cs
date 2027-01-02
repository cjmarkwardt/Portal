namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Removes the virtual machine isolation runs in, where nothing needs it any more. It is made again when set up.
/// </summary>
public sealed record RemoveIsolation : IRequest<Done>
{
    /// <summary>Only stops it, keeping what it holds for when it is set up again.</summary>
    public bool IsKept { get; init; }
}
