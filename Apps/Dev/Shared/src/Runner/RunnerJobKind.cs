namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What a job asks the runner to do.
/// </summary>
public enum RunnerJobKind
{
    /// <summary>Run a local action.</summary>
    Action,

    /// <summary>Run AI work with a local engine.</summary>
    Work,

    /// <summary>Pause work under way softly.</summary>
    Pause,

    /// <summary>Cut work under way off.</summary>
    Stop,

    /// <summary>Join a prompt to work under way.</summary>
    Send,

    /// <summary>Cancel a run.</summary>
    Cancel,

    /// <summary>Forget a removed engine, with its key and a sign-in nothing else uses.</summary>
    Forget,

    /// <summary>Install the tool an engine's provider needs, if it is not there.</summary>
    Install,

    /// <summary>Remove what is kept of a change that was merged, cancelled or deleted.</summary>
    Drop,

    /// <summary>Answer a question without files, such as a title.</summary>
    Ask,

    /// <summary>Forget the conversations of a change.</summary>
    ForgetConversations,

    /// <summary>Run Check, Build or Deploy of a release, in isolation.</summary>
    Script,

    /// <summary>Remove everything kept of a suite that is gone. Only given to a runner of this version.</summary>
    DropSuite,

    /// <summary>Answer a question about the files of a change or a line, which are only read.</summary>
    Chat
}
