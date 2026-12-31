namespace Markwardt.Portal.Dev;

/// <summary>A suite's records, kept in <c>suite.db</c> in its repositories' folder.</summary>
internal sealed class SuiteState
{
    /// <summary>Creates an empty state.</summary>
    /// <param name="id">The suite.</param>
    /// <param name="location">Its folder.</param>
    public SuiteState(string id, string location)
    {
        Id = id;
        Location = location;
        All = [Root, Products, Lines, Changes, Releases, Jobs, Runs, Attachments, Imports, Help];
    }

    /// <summary>The suite's identifier.</summary>
    public string Id { get; }

    /// <summary>The folder of its records and repositories, where the portal has it now.</summary>
    public string Location { get; set; }

    /// <summary>The folder of its release files, or null when that cannot be reached.</summary>
    public string? ReleaseRoot { get; set; }

    /// <summary>The folder of its attached files, or null when that cannot be reached.</summary>
    public string? AttachmentRoot { get; set; }

    /// <summary>The folder of its release files.</summary>
    /// <exception cref="DevException">It cannot be reached.</exception>
    public string ReleaseFolder => ReleaseRoot ?? throw new DevException("The release files cannot be reached just now.", 503);

    /// <summary>The folder of its attached files.</summary>
    /// <exception cref="DevException">It cannot be reached.</exception>
    public string AttachmentFolder => AttachmentRoot ?? throw new DevException("The attached files cannot be reached just now.", 503);

    /// <summary>The database file.</summary>
    public string File => Path.Combine(Location, "suite.db");

    /// <summary>Where the worker finds the suite.</summary>
    public SuiteRef Ref => new() { Id = Id, Location = Location };

    /// <summary>Every kind of document.</summary>
    public IReadOnlyList<IDocuments> All { get; }

    /// <summary>The suite's own record.</summary>
    public SuiteData Data => Root.Find(Id) ?? Root.Add(new() { Id = Id });

    /// <summary>Products.</summary>
    public Documents<ProductData> Products { get; } = new("product", item => item.Id);

    /// <summary>The product a single product suite shows, which one still being imported does not have yet.</summary>
    public ProductData? Sole => Data.IsSingle ? Products.FirstOrDefault(product => product.State == LifeState.Active) : null;

    /// <summary>Lines.</summary>
    public Documents<LineData> Lines { get; } = new("line", item => item.Id);

    /// <summary>Changes.</summary>
    public Documents<ChangeData> Changes { get; } = new("change", item => item.Id);

    /// <summary>Releases.</summary>
    public Documents<ReleaseData> Releases { get; } = new("release", item => item.Id);

    /// <summary>Jobs under way.</summary>
    public Documents<JobData> Jobs { get; } = new("job", item => item.Id);

    /// <summary>Runs of actions.</summary>
    public Documents<RunData> Runs { get; } = new("run", item => item.Id);

    /// <summary>Attached files.</summary>
    public Documents<AttachmentData> Attachments { get; } = new("attachment", item => item.Id);

    /// <summary>Products being imported.</summary>
    public Documents<ImportData> Imports { get; } = new("import", item => item.Id);

    /// <summary>The help chats, one for each user who has one.</summary>
    public Documents<HelpData> Help { get; } = new("help", item => item.Id);

    private Documents<SuiteData> Root { get; } = new("suite", item => item.Id);
}
