namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A request of Dev's web app or runner, sent as JSON to <c>api/rpc/{type name}</c>.
/// </summary>
/// <typeparam name="TResponse">What it is answered with.</typeparam>
public interface IRequest<TResponse>;
