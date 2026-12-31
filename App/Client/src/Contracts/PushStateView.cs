namespace Markwardt.Portal.Api;

/// <summary>
/// Whether a browser is told of new messages.
/// </summary>
public sealed record PushStateView
{
    /// <summary>Gets a value indicating whether it is.</summary>
    public bool On { get; init; }
}
