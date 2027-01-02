namespace Markwardt.Portal;

/// <summary>
/// What the system says of a file, folder or link itself, never of what a link leads to.
/// </summary>
internal sealed record FileFacts
{
    /// <summary>Gets the device it is on, which one drive has one of, or several.</summary>
    public required ulong Device { get; init; }

    /// <summary>Gets its number on the device, which every name of one file shares.</summary>
    public required ulong Number { get; init; }

    /// <summary>Gets how many names it has.</summary>
    public required uint Names { get; init; }

    /// <summary>Gets what kind of thing it is, as the system numbers them.</summary>
    public required int Kind { get; init; }

    /// <summary>Gets its permissions.</summary>
    public required UnixFileMode Mode { get; init; }

    /// <summary>Gets its size, in bytes.</summary>
    public required long Size { get; init; }

    /// <summary>Gets the room it takes, in bytes, which is less than its size where it has holes.</summary>
    public required long Room { get; init; }

    /// <summary>Gets when it was last read, in seconds and the nanoseconds after them.</summary>
    public required (long Seconds, long Nanoseconds) Read { get; init; }

    /// <summary>Gets when it was last written, in seconds and the nanoseconds after them.</summary>
    public required (long Seconds, long Nanoseconds) Written { get; init; }

    /// <summary>Gets when it was last written, in ticks.</summary>
    public long WrittenTicks => DateTime.UnixEpoch.Ticks + (Written.Seconds * TimeSpan.TicksPerSecond) + (Written.Nanoseconds / TimeSpan.NanosecondsPerTick);

    /// <summary>Gets a value indicating whether it is a folder.</summary>
    public bool IsFolder => Kind == 0x4000;

    /// <summary>Gets a value indicating whether it is a file with contents.</summary>
    public bool IsFile => Kind == 0x8000;

    /// <summary>Gets a value indicating whether it is a symbolic link.</summary>
    public bool IsLink => Kind == 0xA000;
}
