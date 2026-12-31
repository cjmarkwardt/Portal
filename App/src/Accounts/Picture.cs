namespace Markwardt.Portal;

/// <summary>
/// What the start of a picture's file says it is.
/// </summary>
/// <param name="Type">The media type.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
internal sealed record Picture(string Type, int Width, int Height)
{
    /// <summary>Reads a whole PNG, JPEG or WebP file, or gives nothing for anything else.</summary>
    public static Picture? Read(ReadOnlySpan<byte> file)
        => Png(file) ?? Jpeg(file) ?? WebP(file);

    private static Picture? Png(ReadOnlySpan<byte> file)
        => file.Length >= 45 && file.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) && file[12..16].SequenceEqual("IHDR"u8) && file[^8..^4].SequenceEqual("IEND"u8)
            ? new Picture("image/png", BinaryPrimitives.ReadInt32BigEndian(file[16..]), BinaryPrimitives.ReadInt32BigEndian(file[20..]))
            : null;

    private static Picture? Jpeg(ReadOnlySpan<byte> file)
    {
        if (file.Length < 4 || file[0] != 0xFF || file[1] != 0xD8 || file[^2] != 0xFF || file[^1] != 0xD9)
        {
            return null;
        }

        // Segment after segment, up to the one that states the size.
        int at = 2;
        while (at + 9 < file.Length && file[at] == 0xFF)
        {
            byte marker = file[at + 1];
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                return new Picture("image/jpeg", BinaryPrimitives.ReadUInt16BigEndian(file[(at + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(file[(at + 5)..]));
            }

            if (marker == 0xDA)
            {
                return null;
            }

            at += marker == 0xFF ? 1 : 2 + BinaryPrimitives.ReadUInt16BigEndian(file[(at + 2)..]);
        }

        return null;
    }

    private static Picture? WebP(ReadOnlySpan<byte> file)
    {
        if (file.Length < 30 || !file.StartsWith("RIFF"u8) || !file[8..12].SequenceEqual("WEBP"u8) || BinaryPrimitives.ReadUInt32LittleEndian(file[4..]) > (uint)(file.Length - 8))
        {
            return null;
        }

        ReadOnlySpan<byte> kind = file[12..16];
        if (kind.SequenceEqual("VP8 "u8) && file[23] == 0x9D && file[24] == 0x01 && file[25] == 0x2A)
        {
            return new Picture("image/webp", BinaryPrimitives.ReadUInt16LittleEndian(file[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(file[28..]) & 0x3FFF);
        }

        if (kind.SequenceEqual("VP8L"u8) && file[20] == 0x2F)
        {
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(file[21..]);
            return new Picture("image/webp", (int)(size & 0x3FFF) + 1, (int)((size >> 14) & 0x3FFF) + 1);
        }

        // The extended form, without its animation flag.
        return kind.SequenceEqual("VP8X"u8) && (file[20] & 0x02) == 0
            ? new Picture("image/webp", (file[24] | file[25] << 8 | file[26] << 16) + 1, (file[27] | file[28] << 8 | file[29] << 16) + 1)
            : null;
    }
}
