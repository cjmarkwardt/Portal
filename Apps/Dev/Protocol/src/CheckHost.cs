namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Asks whether the server has the programs Dev needs installed; the text says what is missing, and is empty when nothing is.
/// </summary>
public sealed record CheckHost : IRequest<TextResult>;
