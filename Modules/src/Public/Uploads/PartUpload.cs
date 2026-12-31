namespace Markwardt.Portal.Modules;

/// <summary>One part of a file that is sent in parts, so that no request is larger than what is in front allows.</summary>
public sealed record PartUpload
{
    /// <summary>Gets the most one part may be, in bytes.</summary>
    public static int LargestPart { get; } = 16 * 1024 * 1024;

    /// <summary>Gets the folder unfinished files are kept in, which is for nothing else.</summary>
    public required string Folder { get; init; }

    /// <summary>Gets who sends it. Only the same sender goes on with it.</summary>
    public required string Owner { get; init; }

    /// <summary>Gets what else the sender's unfinished files count against, such as their address.</summary>
    public IReadOnlyList<string> Also { get; init; } = [];

    /// <summary>Gets the identifier the sender gave the upload: 32 hexadecimal digits.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the size of the whole file, in bytes.</summary>
    public required long Size { get; init; }

    /// <summary>Gets where in the file the part starts.</summary>
    public required long Offset { get; init; }

    /// <summary>Gets the most the sender's unfinished files may come to together, this one included.</summary>
    public long Allowance { get; init; } = long.MaxValue;
}
