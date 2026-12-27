namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What is set for all of Dev.
/// </summary>
public sealed record DevSettings
{
    /// <summary>Processors of the virtual machine.</summary>
    public int VmCpus { get; init; } = 4;

    /// <summary>Its memory.</summary>
    public int VmMemoryGb { get; init; } = 8;

    /// <summary>Its own disk.</summary>
    public int VmDiskGb { get; init; } = 40;

    /// <summary>The largest a suite's disk image may grow.</summary>
    public int SuiteDiskGb { get; init; } = 100;

    /// <summary>How much AI work and how many remote actions run at once.</summary>
    public int MaxConcurrent { get; init; } = 2;

    /// <summary>Whether text can be dictated.</summary>
    public bool DictationEnabled { get; init; } = false;

    /// <summary>none, openai or local.</summary>
    public string ImageService { get; init; } = "none";

    /// <summary>The address of a local image server.</summary>
    public string? ImageServer { get; init; }

    /// <summary>The checkpoint of a local image server.</summary>
    public string? ImageModel { get; init; }

    /// <summary>Whether an OpenAI key is saved.</summary>
    public bool HasImageKey { get; init; } = false;

    /// <summary>A new OpenAI key; null keeps the saved one.</summary>
    public string? ImageKey { get; init; }
}
