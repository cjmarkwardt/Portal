namespace Markwardt.Portal.Dev;

/// <summary>A failure the user is told of.</summary>
/// <param name="message">What to tell.</param>
/// <param name="status">The HTTP status.</param>
internal sealed class DevException(string message, int status = 400) : Exception(message)
{
    /// <summary>The HTTP status.</summary>
    public int Status => status;

    /// <summary>Whether the same is likely to succeed shortly, as what answers is away.</summary>
    public bool IsPassing => status == 503;

    /// <summary>The viewer may not do this.</summary>
    /// <param name="message">What to tell.</param>
    /// <returns>The failure.</returns>
    public static DevException Forbidden(string message = "You may not do that.")
        => new(message, 403);

    /// <summary>There is no such thing, or the viewer may not know of it.</summary>
    /// <param name="what">What was asked for.</param>
    /// <returns>The failure.</returns>
    public static DevException Missing(string what = "That")
        => new($"{what} was not found.", 404);
}
