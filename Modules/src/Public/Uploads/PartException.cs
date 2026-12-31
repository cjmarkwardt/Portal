namespace Markwardt.Portal.Modules;

/// <summary>A part that is not taken. The message is for whoever sent it.</summary>
/// <param name="message">Why.</param>
/// <param name="status">The HTTP status to answer with.</param>
public sealed class PartException(string message, int status) : Exception(message)
{
    /// <summary>Gets the HTTP status to answer with.</summary>
    public int Status => status;
}
