namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Why something could not be done, in words for the user.
/// </summary>
/// <param name="message">The words.</param>
/// <param name="status">The status the server answered with.</param>
internal sealed class DevError(string message, HttpStatusCode? status = null) : Exception(message)
{
    /// <summary>Gets the status the server answered with.</summary>
    public HttpStatusCode? Status { get; } = status;
}
