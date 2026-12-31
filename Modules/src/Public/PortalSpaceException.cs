namespace Markwardt.Portal.Modules;

/// <summary>
/// A Space cannot be used: it cannot be reached or has too little free room.
/// </summary>
/// <param name="message">What is wrong, fit to show to people.</param>
public sealed class PortalSpaceException(string message) : Exception(message);
