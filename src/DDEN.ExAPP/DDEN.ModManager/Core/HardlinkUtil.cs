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

    public static bool DeployFile(string sourceFile, string targetFile, bool preferHardlink, out bool usedHardlink)
    {
        usedHardlink = false;
        string? dir = Path.GetDirectoryName(targetFile);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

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

    public static bool TryCreateHardlink(string existingFile, string newLinkFile)
    {
        try
        {
            if (!File.Exists(existingFile)) return false;
            string? root1 = Path.GetPathRoot(Path.GetFullPath(existingFile));
            string? root2 = Path.GetPathRoot(Path.GetFullPath(newLinkFile));
            if (!string.Equals(root1, root2, StringComparison.OrdinalIgnoreCase)) return false;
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
