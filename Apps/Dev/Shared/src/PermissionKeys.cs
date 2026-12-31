namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The keys of what a viewer may do in a suite or on a product, which their role decides.
/// </summary>
public static class PermissionKeys
{
    /// <summary>Reading changes with their files and discussions, which whoever sees the product's files may too.</summary>
    public static readonly string SeeChanges = "see-changes";

    /// <summary>Taking part in changes: reporting, commenting, following and hearing of them.</summary>
    public static readonly string Report = "report";

    /// <summary>Adding a change open for work, and opening a report.</summary>
    public static readonly string AddChanges = "add-changes";

    /// <summary>Seeing a change's AI work, its prompts, and why it paused or failed.</summary>
    public static readonly string SeeWork = "see-work";

    /// <summary>The key download.</summary>
    public static readonly string Download = "download";

    /// <summary>The key see-files.</summary>
    public static readonly string SeeFiles = "see-files";

    /// <summary>The key edit-prompts.</summary>
    public static readonly string EditPrompts = "edit-prompts";

    /// <summary>The key run-ai.</summary>
    public static readonly string RunAi = "run-ai";

    /// <summary>The key merge.</summary>
    public static readonly string Merge = "merge";

    /// <summary>The key triage.</summary>
    public static readonly string Triage = "triage";

    /// <summary>The key replicate.</summary>
    public static readonly string Replicate = "replicate";

    /// <summary>The key cancel.</summary>
    public static readonly string Cancel = "cancel";

    /// <summary>The key delete-changes.</summary>
    public static readonly string DeleteChanges = "delete-changes";

    /// <summary>The key moderate.</summary>
    public static readonly string Moderate = "moderate";

    /// <summary>The key manage-releases.</summary>
    public static readonly string ManageReleases = "manage-releases";

    /// <summary>The key manage-lines.</summary>
    public static readonly string ManageLines = "manage-lines";

    /// <summary>Edit what a product adds to the instructions.</summary>
    public static readonly string ProductInstructions = "product-instructions";

    /// <summary>Merge a change the AI rejected.</summary>
    public static readonly string MergeRejected = "merge-rejected";

    /// <summary>The key edit-instructions.</summary>
    public static readonly string EditInstructions = "edit-instructions";

    /// <summary>The key product-labels.</summary>
    public static readonly string ProductLabels = "product-labels";

    /// <summary>The key suite-labels.</summary>
    public static readonly string SuiteLabels = "suite-labels";

    /// <summary>The key manage-secrets.</summary>
    public static readonly string ManageSecrets = "manage-secrets";

    /// <summary>The key manage-members.</summary>
    public static readonly string ManageMembers = "manage-members";

    /// <summary>The key resources.</summary>
    public static readonly string Resources = "resources";

    /// <summary>The key create-products.</summary>
    public static readonly string CreateProducts = "create-products";

    /// <summary>The key retire-products.</summary>
    public static readonly string RetireProducts = "retire-products";

    /// <summary>The key delete-products.</summary>
    public static readonly string DeleteProducts = "delete-products";

    /// <summary>The key suite-settings.</summary>
    public static readonly string SuiteSettings = "suite-settings";

    /// <summary>The key retire-suite.</summary>
    public static readonly string RetireSuite = "retire-suite";

    /// <summary>The key delete-suite.</summary>
    public static readonly string DeleteSuite = "delete-suite";

    /// <summary>The key product-access.</summary>
    public static readonly string ProductAccess = "product-access";

    /// <summary>Registering a runner and asking for help: developing anywhere in the suite.</summary>
    public static readonly string Develop = "develop";

    /// <summary>Adding own agents to the suite.</summary>
    public static readonly string AddAgents = "add-agents";

    /// <summary>Speaking instead of typing, which the server's computer turns into text.</summary>
    public static readonly string Dictate = "dictate";

    /// <summary>Making suite agents, setting defaults, assigning suite jobs and removing agents.</summary>
    public static readonly string ManageAgents = "manage-agents";
}
