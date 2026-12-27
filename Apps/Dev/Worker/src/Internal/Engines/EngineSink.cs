namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Is told what an engine reports while it works.
/// </summary>
internal interface IEngineSink
{
    /// <summary>Is told that the conversation holds the prompt, so work interrupted from now on only needs to go on.</summary>
    void Accepted();

    /// <summary>Takes a status update.</summary>
    /// <param name="text">The update.</param>
    void Status(string text);

    /// <summary>Takes usage.</summary>
    /// <param name="tokens">Tokens used since the last report.</param>
    /// <param name="windows">The subscription's windows, when reported.</param>
    void Usage(long tokens, IReadOnlyList<UsageWindow> windows);
}
