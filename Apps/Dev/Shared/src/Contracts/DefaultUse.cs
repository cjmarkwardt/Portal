namespace Markwardt.Portal.Dev.Shared;

/// <summary>What a suite, or a product of it, has a default agent for.</summary>
public enum DefaultUse
{
    /// <summary>Changes that were given no agent, and every other use that names none.</summary>
    NewChanges,

    /// <summary>Cycles that name no agents.</summary>
    Missions,

    /// <summary>Side chats that were given no agent.</summary>
    SideChats,

    /// <summary>Merging changes.</summary>
    Merges,

    /// <summary>Checking, fixing and summarizing releases.</summary>
    Releases,

    /// <summary>Titling and labeling changes.</summary>
    TitlesAndLabels,

    /// <summary>Suggesting labels.</summary>
    LabelSuggestions,

    /// <summary>Answering questions about Dev, which is only the suite's.</summary>
    Help
}
