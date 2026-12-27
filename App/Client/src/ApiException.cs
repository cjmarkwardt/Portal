namespace Markwardt.Portal.Client;

/// <summary>
/// The portal refused to answer.
/// </summary>
/// <param name="message">Why.</param>
internal sealed class ApiException(string message) : Exception(message);
