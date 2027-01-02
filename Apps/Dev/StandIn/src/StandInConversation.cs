namespace Markwardt.Portal.Dev.StandIn;

/// <summary>
/// What the stand-in remembers of one session.
/// </summary>
internal sealed class StandInConversation
{
    /// <summary>Gets the prompts given.</summary>
    public List<string> Prompts { get; } = [];

    /// <summary>Gets the directives not carried out yet.</summary>
    public List<string> Pending { get; } = [];

    /// <summary>Gets what it will say at the end.</summary>
    public List<string> Said { get; } = [];

    /// <summary>Gets or sets the kind of line it will say the change belongs on.</summary>
    public string? Line { get; set; }

    /// <summary>Gets or sets whether it is to end what it does at once.</summary>
    public bool IsStopped { get => Volatile.Read(ref field); set => Volatile.Write(ref field, value); }
}
