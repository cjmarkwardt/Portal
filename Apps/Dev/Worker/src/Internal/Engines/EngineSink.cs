namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Is told what an engine reports while it works.
/// </summary>
internal interface IEngineSink
{
    /// <summary>Is told that the conversation holds the prompt, so work interrupted from now on only needs to go on.</summary>
    void Accepted();

    /// <summary>Is told that the prompt waits for the model, or that it no longer does.</summary>
    /// <param name="isWaiting">Whether it waits.</param>
    void Waiting(bool isWaiting);

    /// <summary>Takes a status update.</summary>
    /// <param name="text">The update.</param>
    void Status(string text);

    /// <summary>Takes usage.</summary>
    /// <param name="tokens">Tokens used since the last report.</param>
    /// <param name="windows">The subscription's windows, when reported.</param>
    void Usage(long tokens, IReadOnlyList<UsageWindow> windows);

    /// <summary>Takes the model the work runs with.</summary>
    /// <param name="model">The model, named as the provider's list has it.</param>
    void Runs(string model);

    /// <summary>Takes what a helper used of the engine it runs on.</summary>
    /// <param name="use">The use.</param>
    void Helped(HelperUse use);

    /// <summary>Is told that a task was handed to a helper, or that one ended.</summary>
    /// <param name="task">The task.</param>
    void Handed(HelperTask task);

    /// <summary>Has images made.</summary>
    /// <param name="request">What to make.</param>
    /// <param name="folder">The folder with the files given for it, where those made are put too.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>The images, or why there are none.</returns>
    Task<ImageAnswer> Image(ImageRequest request, string folder, CancellationToken cancellation = default);
}
