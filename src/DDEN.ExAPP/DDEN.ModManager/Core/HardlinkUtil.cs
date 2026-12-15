using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DDEN.ModManager.Core;

public static class HardlinkUtil
{
    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkNative(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(IntPtr hFile, out ByHandleFileInformation lpFileInformation);

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    public static bool IsSameVolume(string pathA, string pathB)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(pathA) || string.IsNullOrWhiteSpace(pathB)) return false;
            string? rootA = Path.GetPathRoot(Path.GetFullPath(pathA));
            string? rootB = Path.GetPathRoot(Path.GetFullPath(pathB));
            return !string.IsNullOrEmpty(rootA) && string.Equals(rootA, rootB, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool TryGetFileIdentity(string path, out uint volumeSerial, out uint indexHigh, out uint indexLow)
    {
        volumeSerial = indexHigh = indexLow = 0;
        try
        {
            if (!File.Exists(path)) return false;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (GetFileInformationByHandle(fs.SafeFileHandle.DangerousGetHandle(), out var info))
            {
                volumeSerial = info.VolumeSerialNumber;
                indexHigh = info.FileIndexHigh;
                indexLow = info.FileIndexLow;
                return true;
            }
        }
        catch { }
        return false;
    }

    public static bool AreSameFile(string pathA, string pathB)
    {
        if (!TryGetFileIdentity(pathA, out uint vA, out uint hA, out uint lA)) return false;
        if (!TryGetFileIdentity(pathB, out uint vB, out uint hB, out uint lB)) return false;
        return vA == vB && hA == hB && lA == lB;
    }

    public static bool DeployFile(string sourceFile, string targetFile, bool preferHardlink, out bool usedHardlink)
    {
        usedHardlink = false;
        string? dir = Path.GetDirectoryName(targetFile);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        if (preferHardlink && AreSameFile(sourceFile, targetFile))
        {
            usedHardlink = true;
            return true;
        }

        if (File.Exists(targetFile))
        {
            File.SetAttributes(targetFile, FileAttributes.Normal);
            File.Delete(targetFile);
        }

        if (preferHardlink && TryCreateHardlink(sourceFile, targetFile))
        {
            usedHardlink = true;
            return true;
        }

        File.Copy(sourceFile, targetFile, overwrite: true);
        return true;
    }

    /// <summary>
    /// Ensures <paramref name="libFile"/> mirrors <paramref name="gameFile"/> via NTFS hardlink when on the same volume,
    /// without disturbing <paramref name="gameFile"/>; falls back to copy across volumes.
    /// </summary>
    public static void EnsureMirroredHardlink(string gameFile, string libFile, out bool usedHardlink)
    {
        usedHardlink = false;
        if (!File.Exists(gameFile)) return;

        string? libDir = Path.GetDirectoryName(libFile);
        if (!string.IsNullOrEmpty(libDir)) Directory.CreateDirectory(libDir);

        if (AreSameFile(gameFile, libFile))
        {
            usedHardlink = true;
            return;
        }

        if (File.Exists(libFile))
        {
            File.SetAttributes(libFile, FileAttributes.Normal);
            File.Delete(libFile);
        }

        if (IsSameVolume(gameFile, libFile) && TryCreateHardlink(gameFile, libFile))
        {
            usedHardlink = true;
            return;
        }

        File.Copy(gameFile, libFile, overwrite: true);
    }

    /// <summary>
    /// Removes the mirror link at <paramref name="libFile"/> when <paramref name="gameFile"/> exists,
    /// cleanly dropping hardlink count back to 1 without modifying <paramref name="gameFile"/>.
    /// </summary>
    public static void DecoupleHardlink(string gameFile, string libFile)
    {
        if (!File.Exists(libFile) || !File.Exists(gameFile)) return;
        File.SetAttributes(libFile, FileAttributes.Normal);
        File.Delete(libFile);
    }

    public static bool TryCreateHardlink(string existingFile, string newLinkFile)
    {
        try
        {
            if (!File.Exists(existingFile)) return false;
            if (!IsSameVolume(existingFile, newLinkFile)) return false;
            return CreateHardLinkNative(newLinkFile, existingFile, IntPtr.Zero);
        }
        catch
        {
            return false;
        }
    }

    public static uint GetLinkCount(string path)
    {
        try
        {
            if (!File.Exists(path)) return 0;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (GetFileInformationByHandle(fs.SafeFileHandle.DangerousGetHandle(), out var info))
                return info.NumberOfLinks;
        }
        catch { }
        return 1;
    }

    public static bool IsHardlinked(string path) => GetLinkCount(path) > 1;
}
