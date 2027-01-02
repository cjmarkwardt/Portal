namespace Markwardt.Portal.Dev.StandIn;

/// <summary>
/// Passes everything on to a fake session, and tells its conversation first that it is stopped: the fake itself only ends
/// what answers once that comes to its end.
/// </summary>
internal class StoppableSession : DispatchProxy
{
    /// <summary>Makes one.</summary>
    /// <param name="session">The fake.</param>
    /// <param name="conversation">What is told.</param>
    /// <returns>What the worker is given.</returns>
    public static IPromptSession Of(IPromptSession session, StandInConversation conversation)
    {
        IPromptSession stoppable = Create<IPromptSession, StoppableSession>();
        StoppableSession made = (StoppableSession)stoppable;
        (made.session, made.conversation) = (session, conversation);
        return stoppable;
    }

    private IPromptSession session = null!;

    private StandInConversation conversation = null!;

    /// <inheritdoc />
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod!.Name is nameof(IPromptSession.Stop) or nameof(IPromptSession.Interrupt) or nameof(IDisposable.Dispose) or nameof(IAsyncDisposable.DisposeAsync))
        {
            conversation.IsStopped = true;
        }

        return targetMethod.Invoke(session, BindingFlags.DoNotWrapExceptions, null, args, null);
    }
}
