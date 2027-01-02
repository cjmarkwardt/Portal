namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file's content.
/// </summary>
public sealed record FileContent
{
    /// <summary>The path.</summary>
    public required string Path { get; init; }

    /// <summary>The text, or null when it is not text.</summary>
    public string? Text { get; init; }

    /// <summary>A data URL when it is an image.</summary>
    public string? ImageUrl { get; init; }

    /// <summary>Bytes.</summary>
    public long Size { get; init; } = 0;

    /// <summary>Whether only the start is here.</summary>
    public bool IsTruncated { get; init; } = false;
}

/// <summary>
/// What is shown of a file, the same wherever it is read.
/// </summary>
public static class FileContentExtensions
{
    private static readonly int textLimit = 500_000;

    private static readonly int imageLimit = 5 * 1024 * 1024;

    private static readonly Dictionary<string, string> images = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".bmp"] = "image/bmp",
        [".ico"] = "image/x-icon",
        [".svg"] = "image/svg+xml"
    };

    extension(FileContent)
    {
        /// <summary>Gets the size of the largest picture that is shown.</summary>
        public static int PictureLimit => imageLimit;

        /// <summary>Gets how many bytes from the start of a file show it.</summary>
        /// <param name="path">The file.</param>
        /// <param name="size">Its size.</param>
        /// <returns>The number of bytes.</returns>
        public static int ShownBytes(string path, long size)
            => (int)Math.Min(size, images.ContainsKey(Path.GetExtension(path)) && size <= imageLimit ? imageLimit : textLimit);

        /// <summary>Describes a file by what was read of it.</summary>
        /// <param name="path">The file.</param>
        /// <param name="size">Its size.</param>
        /// <param name="bytes">Its start, or all of it.</param>
        /// <returns>What is shown.</returns>
        public static FileContent Shown(string path, long size, ReadOnlySpan<byte> bytes)
        {
            bytes = bytes[..Math.Min(bytes.Length, ShownBytes(path, size))];
            string? image = images.TryGetValue(Path.GetExtension(path), out string? type) && size <= imageLimit ? $"data:{type};base64,{Convert.ToBase64String(bytes)}" : null;
            ReadOnlySpan<byte> start = bytes[..Math.Min(bytes.Length, textLimit)];
            string? text = start.Contains((byte)0) ? null : Encoding.UTF8.GetString(start);

            // A cut through a character leaves one replacement character at the end, which does not make it binary.
            if (text is not null && text.AsSpan(0, Math.Max(0, text.Length - 3)).Contains('\uFFFD'))
            {
                text = null;
            }

            return new FileContent { Path = path, Size = size, ImageUrl = image, Text = text, IsTruncated = size > bytes.Length };
        }
    }
}
