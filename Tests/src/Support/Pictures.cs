namespace Markwardt.Portal.Tests;

/// <summary>
/// Picture files as far as the portal reads them: the start that states the size and the end of a whole file.
/// </summary>
internal static class Pictures
{
    public static byte[] Png(int width, int height)
        => [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, .. Number(width), .. Number(height), 8, 2, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, .. "IEND"u8, 0xAE, 0x42, 0x60, 0x82,
        ];

    private static byte[] Number(int value)
        => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
}
