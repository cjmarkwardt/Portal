namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Requests that belong together.
/// </summary>
internal interface IRequestGroup
{
    /// <summary>Says how each is answered.</summary>
    /// <param name="routes">Takes the handlers.</param>
    void Register(IRoutes routes);
}
