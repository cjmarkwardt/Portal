namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// How the worker runs.
/// </summary>
public sealed record WorkerSettings
{
    /// <summary>Processors of the virtual machine.</summary>
    public int VmCpus { get; init; } = 4;

    /// <summary>Its memory.</summary>
    public int VmMemoryGb { get; init; } = 8;

    /// <summary>Its own disk.</summary>
    public int VmDiskGb { get; init; } = 40;

    /// <summary>The largest a suite's disk image may grow.</summary>
    public int SuiteDiskGb { get; init; } = 100;

    /// <summary>How many AI jobs, runs and builds run at once.</summary>
    public int MaxConcurrent { get; init; } = 2;

    /// <summary>Whether text is dictated.</summary>
    public bool DictationEnabled { get; init; } = false;

    /// <summary>none, openai or local.</summary>
    public string ImageService { get; init; } = "none";

    /// <summary>The OpenAI key.</summary>
    public string? ImageKey { get; init; }

    /// <summary>The local image server.</summary>
    public string? ImageServer { get; init; }

    /// <summary>Its checkpoint.</summary>
    public string? ImageModel { get; init; }
}
