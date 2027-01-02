namespace Markwardt.Portal.Dev.StandIn;

/// <summary>
/// Passes everything on to a fake prompter, but only closes its sessions when it is disposed, as a real one's are still
/// stored after the worker ended.
/// </summary>
internal class KeptPrompter : DispatchProxy
{
    /// <summary>Makes one.</summary>
    /// <param name="prompter">The fake.</param>
    /// <param name="conversations">Gets the conversation of a session by its identifier.</param>
    /// <returns>What the worker is given.</returns>
    public static IPrompter Of(FakePrompter prompter, Func<string, StandInConversation> conversations)
    {
        IPrompter kept = Create<IPrompter, KeptPrompter>();
        KeptPrompter made = (KeptPrompter)kept;
        (made.prompter, made.conversations) = (prompter, conversations);
        return kept;
    }

    private FakePrompter prompter = null!;

    private Func<string, StandInConversation> conversations = null!;

    /// <inheritdoc />
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        => targetMethod!.Name == nameof(IAsyncDisposable.DisposeAsync)
            ? Close()
            : targetMethod.Invoke(prompter, BindingFlags.DoNotWrapExceptions, null, args, null) is var result && result is Task<PromptOpened> opening ? Opened(opening) : result;

    private async Task<PromptOpened> Opened(Task<PromptOpened> opening)
    {
        PromptOpened opened = await opening;
        return opened with { Session = StoppableSession.Of(opened.Session, conversations(opened.Session.Id)) };
    }

    private async ValueTask Close()
    {
        foreach (FakePromptSession session in prompter.Sessions.Where(session => !session.IsDisposed))
        {
            conversations(session.Id).IsStopped = true;
            await session.DisposeAsync();
        }
    }
}
