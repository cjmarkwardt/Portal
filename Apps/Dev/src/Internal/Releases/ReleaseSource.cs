namespace Markwardt.Portal.Dev;

/// <summary>A release file a script's runner is given.</summary>
/// <param name="Name">Its path in the folder the runner makes.</param>
/// <param name="Sha256">The checksum of its content, which it is fetched by.</param>
/// <param name="Path">Where it is on the server.</param>
internal sealed record ReleaseSource(string Name, string Sha256, string Path);
