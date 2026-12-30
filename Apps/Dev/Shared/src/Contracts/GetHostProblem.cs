namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks what the server's computer lacks that Dev needs; the text is empty when nothing is.
/// </summary>
public sealed record GetHostProblem : IRequest<TextResult>;
