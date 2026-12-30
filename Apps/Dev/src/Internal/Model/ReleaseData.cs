namespace Markwardt.Portal.Dev;

/// <summary>A release or an attempt at one.</summary>
internal sealed record ReleaseData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The product.</summary>
    public string ProductId { get; set; } = "";

    /// <summary>The line.</summary>
    public string LineId { get; set; } = "";

    /// <summary>The version.</summary>
    public string Version { get; set; } = "";

    /// <summary>First number.</summary>
    public int First { get; set; }

    /// <summary>Second number.</summary>
    public int Second { get; set; }

    /// <summary>Third number.</summary>
    public int Third { get; set; }

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>Where the build is.</summary>
    public RunState State { get; set; }

    /// <summary>Retired.</summary>
    public bool IsRetired { get; set; }

    /// <summary>Whether it was ever made.</summary>
    public bool IsPublished { get; set; }

    /// <summary>The commit.</summary>
    public string? Commit { get; set; }

    /// <summary>Notes.</summary>
    public string Notes { get; set; } = "";

    /// <summary>The AI's summary.</summary>
    public string Highlights { get; set; } = "";

    /// <summary>Changes.</summary>
    public List<string> ChangeIds { get; set; } = [];

    /// <summary>Files.</summary>
    public List<WorkerFile> Files { get; set; } = [];

    /// <summary>Linked versions.</summary>
    public List<VersionLink> Links { get; set; } = [];

    /// <summary>Releases built against.</summary>
    public List<string> BuiltAgainst { get; set; } = [];

    /// <summary>Why it failed.</summary>
    public string? Failure { get; set; }

    /// <summary>What was printed.</summary>
    public string Output { get; set; } = "";

    /// <summary>Who made it.</summary>
    public string UserId { get; set; } = "";

    /// <summary>The build under way.</summary>
    public string? JobId { get; set; }

    /// <summary>Whether the build under way makes a retired release again.</summary>
    public bool IsRebuilding { get; set; }

    /// <summary>Gets or sets what is being done to make it.</summary>
    public ReleaseStage Stage { get; set; }

    /// <summary>Gets or sets who the scripts are run for: who made it, restored it or last ran its deploy.</summary>
    public string RunUserId { get; set; } = "";

    /// <summary>Gets or sets the commit Check and Build run on.</summary>
    public string? StepCommit { get; set; }

    /// <summary>Gets or sets the Check script, or null when there is none.</summary>
    public string? CheckScript { get; set; }

    /// <summary>Gets or sets the Build script, or null when there is none.</summary>
    public string? BuildScript { get; set; }

    /// <summary>Gets or sets the script that failed last, which the AI is to fix.</summary>
    public ReleaseStep Broken { get; set; }

    /// <summary>Gets or sets where its deploy is.</summary>
    public DeployState Deploy { get; set; }

    /// <summary>Gets or sets the Deploy script, or null when there is none.</summary>
    public string? DeployScript { get; set; }

    /// <summary>Gets or sets the commit the Deploy script was read from.</summary>
    public string? DeployCommit { get; set; }

    /// <summary>Gets or sets the content of the Deploy script.</summary>
    public string? DeployText { get; set; }

    /// <summary>Gets or sets the checksum of that content, which is what is approved.</summary>
    public string? DeployHash { get; set; }

    /// <summary>Gets or sets why it is not deployed.</summary>
    public string? DeployFailure { get; set; }

    /// <summary>Gets or sets the runs of its scripts.</summary>
    public List<ReleaseRunData> Runs { get; set; } = [];

    /// <summary>Gets or sets the change the AI's last fix is shown as.</summary>
    public string? FixId { get; set; }

    /// <summary>Gets or sets the end of the output of a script that failed, which the AI is to fix.</summary>
    public string? Problem { get; set; }

    /// <summary>Gets or sets the commit of the line the fix started from.</summary>
    public string? FixHead { get; set; }

    /// <summary>Gets or sets the commit that holds what the AI has fixed.</summary>
    public string? FixCommit { get; set; }

    /// <summary>Gets or sets how many times the AI has tried to fix it.</summary>
    public int Fixes { get; set; }

    /// <summary>Gets or sets what the AI said of its fixes.</summary>
    public List<string> Said { get; set; } = [];

    /// <summary>Gets or sets the runners that keep files of its fix.</summary>
    public HashSet<string> RunnerIds { get; set; } = [];
}
