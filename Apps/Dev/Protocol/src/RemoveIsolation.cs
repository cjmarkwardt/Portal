namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Removes the virtual machine isolation runs in, where nothing needs it any more. It is made again when set up.
/// </summary>
public sealed record RemoveIsolation : IRequest<Done>;
