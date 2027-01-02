namespace Markwardt.Portal;

/// <summary>
/// What the system does with files that .NET has no way to ask for, or does differently: its own rename copies where
/// two drives are involved.
/// </summary>
internal static class UnixFiles
{
    private static readonly int missing = 2;
    private static readonly int busy = 16;
    private static readonly int crossing = 18;
    private static readonly int notAFolder = 20;

    // Paths are taken from the working folder, and a link is looked at itself.
    private static readonly int here = -100;
    private static readonly int noFollow = 0x100;
    private static readonly uint basic = 0x7FF;
    private static readonly int closeOnExec = 0x80000;
    private static readonly int notNeeded = 4;

    /// <summary>Gets what is at a path, or <see langword="null" /> when nothing is.</summary>
    public static FileFacts? Look(string path)
    {
        byte[] found = new byte[256];
        if (Statx(here, path, noFollow, basic, found) != 0)
        {
            int error = Marshal.GetLastPInvokeError();
            return error == missing || error == notAFolder ? null : throw Failed(path, error);
        }

        // The layout is the same on every architecture, which that of stat is not.
        ReadOnlySpan<byte> fields = found;
        int mode = MemoryMarshal.Read<ushort>(fields[0x1C..]);
        return new()
        {
            Device = ((ulong)MemoryMarshal.Read<uint>(fields[0x88..]) << 32) | MemoryMarshal.Read<uint>(fields[0x8C..]),
            Number = MemoryMarshal.Read<ulong>(fields[0x20..]),
            Names = MemoryMarshal.Read<uint>(fields[0x10..]),
            Kind = mode & 0xF000,
            Mode = (UnixFileMode)(mode & 0xFFF),
            Size = MemoryMarshal.Read<long>(fields[0x28..]),
            Room = MemoryMarshal.Read<long>(fields[0x30..]) * 512,
            Read = (MemoryMarshal.Read<long>(fields[0x40..]), MemoryMarshal.Read<uint>(fields[0x48..])),
            Written = (MemoryMarshal.Read<long>(fields[0x70..]), MemoryMarshal.Read<uint>(fields[0x78..])),
        };
    }

    /// <summary>Renames a file or folder, or returns <see langword="false" /> when that would cross drives.</summary>
    public static bool Rename(string from, string to)
    {
        if (RenameFile(from, to) == 0)
        {
            return true;
        }

        int error = Marshal.GetLastPInvokeError();
        return error == crossing ? false : throw Failed(from, error);
    }

    /// <summary>Gives a file another name.</summary>
    public static void Link(string file, string name)
        => Check(name, LinkFile(file, name));

    /// <summary>Removes an empty folder, or returns <see langword="false" /> when a drive is mounted on it.</summary>
    public static bool Remove(string folder)
    {
        if (RemoveFolder(folder) == 0)
        {
            return true;
        }

        int error = Marshal.GetLastPInvokeError();
        return error == busy ? false : throw Failed(folder, error);
    }

    /// <summary>Gives a file or folder the times of another.</summary>
    public static void SetTimes(string path, FileFacts other)
        => Check(path, SetTimes(here, path, [other.Read.Seconds, other.Read.Nanoseconds, other.Written.Seconds, other.Written.Nanoseconds], noFollow));

    /// <summary>Waits until everything written to the drive of a folder is on it.</summary>
    public static void Flush(string folder)
    {
        int handle = Open(folder, closeOnExec);
        Check(folder, handle);
        try
        {
            Check(folder, FlushDrive(handle));
        }
        finally
        {
            _ = Close(handle);
        }
    }

    /// <summary>Has what is next read of a file come from its drive rather than from memory.</summary>
    public static void Forget(FileStream file)
        => _ = Advise(file.SafeFileHandle, 0, 0, notNeeded);

    private static void Check(string path, int result)
    {
        if (result < 0)
        {
            throw Failed(path, Marshal.GetLastPInvokeError());
        }
    }

    private static IOException Failed(string path, int error)
        => new($"{Marshal.GetPInvokeErrorMessage(error)}: {path}", error);

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int Statx(int folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, [Out] byte[] found);

    [DllImport("libc", EntryPoint = "rename", SetLastError = true)]
    private static extern int RenameFile([MarshalAs(UnmanagedType.LPUTF8Str)] string from, [MarshalAs(UnmanagedType.LPUTF8Str)] string to);

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int LinkFile([MarshalAs(UnmanagedType.LPUTF8Str)] string file, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport("libc", EntryPoint = "rmdir", SetLastError = true)]
    private static extern int RemoveFolder([MarshalAs(UnmanagedType.LPUTF8Str)] string folder);

    [DllImport("libc", EntryPoint = "utimensat", SetLastError = true)]
    private static extern int SetTimes(int folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, long[] times, int flags);

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "syncfs", SetLastError = true)]
    private static extern int FlushDrive(int handle);

    [DllImport("libc", EntryPoint = "close")]
    private static extern int Close(int handle);

    [DllImport("libc", EntryPoint = "posix_fadvise")]
    private static extern int Advise(SafeHandle file, long start, long length, int advice);
}
