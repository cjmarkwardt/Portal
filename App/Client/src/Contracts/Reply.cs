namespace Markwardt.Portal.Api;

/// <summary>
/// The outcome of an action.
/// </summary>
public sealed record Reply
{
    /// <summary>Gets what to tell.</summary>
    public string? Message { get; init; }

    /// <summary>Gets a value indicating whether it is bad news.</summary>
    public bool IsError { get; init; }

    /// <summary>Gets a link to pass on, shown once.</summary>
    public string? Link { get; init; }

    /// <summary>Gets where the browser goes next.</summary>
    public string? Url { get; init; }

    /// <summary>Gets a value indicating whether a mailed code is to be entered next.</summary>
    public bool NeedsCode { get; init; }
}
