namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The backups of all suites, for portal admins.
/// </summary>
public sealed record GetBackups : IRequest<BackupsView>;
