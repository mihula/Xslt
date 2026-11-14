using System.Runtime.InteropServices;
using System.Text;

namespace Xslt.XPath.Security;

/// <summary>What a path names, for <see cref="AccessScope"/>: a read opens a regular file only (SECTEST1-F1: a FIFO below an allowed root blocked the open forever).</summary>
internal enum FileKind
{
    /// <summary>No file (missing, or a directory).</summary>
    Missing,
    /// <summary>A regular file, or a kind this platform cannot tell apart.</summary>
    Regular,
    /// <summary>Exists but is not a regular file: a device, a FIFO, a socket (Linux), and so on.</summary>
    Special,
}

internal static class FileKinds
{
    /// <summary>
    /// Classifies <paramref name="path"/>. The default path is the <c>File.Exists</c> call the reader made before (no allocation, one query; false for a directory), so Windows pays nothing:
    /// a device name never gets here (<c>PathGuard</c> rejects it) and <see cref="FileAttributes"/> cannot show a FIFO. Linux adds one <c>statx</c> for the file type.
    /// Other Unix systems classify as before (no type probe, not verified).
    /// </summary>
    public static FileKind Classify(string path)
    {
        if (!File.Exists(path)) return FileKind.Missing;
        if (OperatingSystem.IsLinux() && IsLinuxSpecial(path)) return FileKind.Special;
        return FileKind.Regular;
    }
    private const int AtFdcwd = -100;
    private const uint StatxType = 1;
    private const int ModeOffset = 28;   // struct statx: stx_mode (u16) follows stx_mask, stx_blksize, stx_attributes, stx_nlink, stx_uid, stx_gid
    private const int FormatMask = 0xF000, RegularFile = 0x8000, DirectoryFile = 0x4000;

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int Statx(int dirfd, byte[] path, int flags, uint mask, byte[] buffer);

    private static bool IsLinuxSpecial(string path)
    {
        try
        {
            var buffer = new byte[256];   // sizeof(struct statx) is 256 on every architecture
            if (Statx(AtFdcwd, Encoding.UTF8.GetBytes(path + "\0"), 0, StatxType, buffer) != 0) return false;   // cannot tell: the open reports what is wrong
            int format = (buffer[ModeOffset] | buffer[ModeOffset + 1] << 8) & FormatMask;
            return format != RegularFile && format != DirectoryFile;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }   // musl or an old libc: not guarded
    }
}
