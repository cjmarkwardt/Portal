namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Has the runner of this computer set up what isolates local engines.
/// </summary>
public sealed record LocalSetUp : IRequest<IsolationSetup>;
