namespace Markwardt.Portal.Dev.Protocol;

/// <summary>What a piece of AI work is.</summary>
public enum JobKind
{
    /// <summary>A prompt's work on a change.</summary>
    Work,

    /// <summary>Merging a change into its line.</summary>
    Merge,

    /// <summary>A summary made to move a change to another engine, which only work saved before there were agents has.</summary>
    Summary,

    /// <summary>Writing a change's title and labels.</summary>
    Title,

    /// <summary>Bringing a change up to date with its line.</summary>
    Update,

    /// <summary>Summarizing what a release holds.</summary>
    Highlights,

    /// <summary>Fixing what the check of a release found.</summary>
    Fix,

    /// <summary>A script of a release, which uses no AI.</summary>
    Script,

    /// <summary>Answering a question of a side chat or to a mission's planner, which alters no file.</summary>
    Chat,

    /// <summary>A mission's planner choosing what its next changes do, which alters no file.</summary>
    Pick,

    /// <summary>A mission's planner taking what developers said into its brief, for which it reads no file.</summary>
    Brief,
}
