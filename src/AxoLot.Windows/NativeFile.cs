using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using AxoLot.Core;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Windows;

/// <summary>
/// Opérations sur un fichier déjà ouvert. Le contrôle et l'action portent sur le même objet,
/// donc remplacer le chemin entre les deux n'a aucun effet.
/// </summary>
internal static class NativeFile
{
    private const uint ReadData = 0x1, ShareRead = 1, ReadAttributes = 0x80, WriteData = 0x2, Delete = 0x10000, ShareAll = 7, ShareReadWrite = 3, OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    private const int FileRenameInformation = 10, FileIdInfo = 18, FileDispositionInfoEx = 21;

    public sealed record Info(string Id, long Size, DateTime LastWriteUtc, FileAttributes Attributes);

    /// <summary>Ouvre sans suivre de lien, et refuse si le chemin réel diffère du chemin demandé.</summary>
    /// <param name="exclusive">Échoue si un programme utilise le fichier ou l'a chargé en mémoire. Rien n'est écrit.</param>
    /// <param name="read">Donne accès au contenu. Sans « exclusive », les autres programmes peuvent seulement le lire.</param>
    public static SafeFileHandle Open(string path, bool forChange = false, bool directory = false, bool exclusive = false, bool read = false)
    {
        CheckSyntax(path);
        var access = directory ? ReadAttributes | 0x21 | (forChange ? Delete : 0) : forChange ? ReadAttributes | Delete : ReadAttributes;
        if (read) access |= ReadData;
        // Windows refuse l'accès en écriture à un programme chargé, mais aussi à tout fichier en lecture seule.
        if (exclusive && !File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly)) access |= WriteData;
        // Un dossier ouvert sans partage « suppression » ne peut être ni déplacé ni remplacé.
        var handle = CreateFileW(@"\\?\" + path, access, exclusive ? 0 : read ? ShareRead : directory ? ShareReadWrite : ShareAll, 0, OpenExisting,
            BackupSemantics | OpenReparsePoint, 0);
        if (handle.IsInvalid)
        {
            var code = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw Failure(code, path);
        }
        try
        {
            var attributes = Read(handle).Attributes;
            if (attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new SafetyException(string.Format(Messages.PathLink, path));
            if (attributes.HasFlag(FileAttributes.Directory) != directory)
                throw new SafetyException(directory ? string.Format(Messages.PathNotFolder, path) : string.Format(Messages.PathNotFile, path));
            if (!string.Equals(FinalPath(handle), path, StringComparison.OrdinalIgnoreCase))
                throw new SafetyException(string.Format(Messages.PathIndirect, path));
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    public static Info Read(SafeFileHandle handle)
    {
        if (!GetFileInformationByHandle(handle, out var info) ||
            !GetFileInformationByHandleEx(handle, FileIdInfo, out var id, Marshal.SizeOf<FileId>()))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        return new(
            $"{id.Volume:x16}-{id.High:x16}{id.Low:x16}",
            ((long)info.SizeHigh << 32) | info.SizeLow,
            DateTime.FromFileTimeUtc(((long)info.WriteHigh << 32) | info.WriteLow),
            (FileAttributes)info.Attributes);
    }

    /// <summary>Nombre de noms du fichier sur le disque.</summary>
    public static uint Links(SafeFileHandle handle) =>
        GetFileInformationByHandle(handle, out var info) ? info.Links : throw new Win32Exception(Marshal.GetLastPInvokeError());

    /// <summary>Renomme vers un dossier ouvert et contrôlé, sans jamais remplacer un fichier existant.</summary>
    public static void Move(SafeFileHandle file, SafeFileHandle directory, string name)
    {
        // L'API Win32 équivalente refuse un dossier donné par descripteur, d'où l'appel natif.
        // FILE_RENAME_INFORMATION en 64 bits : remplacement (0), dossier racine (8), longueur (16), nom (20).
        var bytes = Encoding.Unicode.GetBytes(name);
        var size = 20 + bytes.Length + 4;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(new byte[size], 0, buffer, size);
            Marshal.WriteIntPtr(buffer, 8, directory.DangerousGetHandle());
            Marshal.WriteInt32(buffer, 16, bytes.Length);
            Marshal.Copy(bytes, 0, buffer + 20, bytes.Length);
            var status = NtSetInformationFile(file, out _, buffer, (uint)size, FileRenameInformation);
            if (status != 0) throw Failure(RtlNtStatusToDosError(status), name);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            GC.KeepAlive(directory);
        }
    }

    public static void Destroy(SafeFileHandle file)
    {
        var flags = 0x1 | 0x2 | 0x10; // supprimer, sémantique POSIX, ignorer « lecture seule »
        if (!SetFileInformationByHandle(file, FileDispositionInfoEx, ref flags, sizeof(int)))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    /// <summary>Chemin réel d'un dossier de confiance, liens et noms abrégés résolus.</summary>
    public static string Resolve(string directory)
    {
        using var handle = CreateFileW(directory, ReadAttributes, ShareAll, 0, OpenExisting, BackupSemantics, 0);
        if (handle.IsInvalid) throw Failure(Marshal.GetLastPInvokeError(), directory);
        return FinalPath(handle);
    }

    private static void CheckSyntax(string path)
    {
        // GetFullPath corrige « .. », « / », points et espaces finaux : tout écart est donc suspect.
        if (path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
            path.IndexOf(':', 2) >= 0 || path.AsSpan().IndexOfAny("*?\"<>|\0") >= 0 ||
            !string.Equals(Path.GetFullPath(path), path, StringComparison.Ordinal))
            throw new SafetyException(string.Format(Messages.PathRefused, path));
    }

    private static string FinalPath(SafeFileHandle handle)
    {
        var buffer = new char[32768];
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length) throw new Win32Exception(Marshal.GetLastPInvokeError());
        var path = new string(buffer, 0, (int)length);
        if (!path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            throw new SafetyException(Messages.PathNetwork);
        return path[4..];
    }

    private static Exception Failure(int code, string path) => code switch
    {
        2 or 3 => new SafetyException(string.Format(Messages.PathMissing, path)),
        5 => new SafetyException(string.Format(Messages.PathDenied, path)),
        17 => new SafetyException(Messages.PathVolume),
        32 or 33 => new SafetyException(string.Format(Messages.PathInUse, path)),
        80 or 183 => new SafetyException(string.Format(Messages.PathExists, path)),
        _ => new Win32Exception(code),
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct HandleInfo
    {
        public uint Attributes, CreateLow, CreateHigh, AccessLow, AccessHigh, WriteLow, WriteHigh,
            Serial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileId
    {
        public ulong Volume, Low, High;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out HandleInfo info);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int type, out FileId info, int size);

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, [Out] char[] path, uint length, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatus
    {
        public nint Status, Information;
    }

    [DllImport("ntdll")]
    private static extern int NtSetInformationFile(SafeFileHandle file, out IoStatus io, nint info, uint size, int type);

    [DllImport("ntdll")]
    private static extern int RtlNtStatusToDosError(int status);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int type, ref int info, int size);
}
