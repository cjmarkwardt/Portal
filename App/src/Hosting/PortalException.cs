namespace Markwardt.Portal;

/// <summary>
/// Something the person asking cannot have, with a message meant for them.
/// </summary>
internal sealed class PortalException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PortalException" /> class.
    /// </summary>
    /// <param name="message">What to tell the person.</param>
    /// <param name="inner">What caused it.</param>
    public PortalException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
