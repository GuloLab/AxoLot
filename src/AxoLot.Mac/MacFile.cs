using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using AxoLot.Core;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Mac;

/// <summary>
/// Fichiers ouverts sans jamais traverser de lien, puis déplacés par leur dossier ouvert : le fichier contrôlé est le fichier déplacé.
/// Sources : pages de manuel open(2), rename(2) et stat(2), et les baux de fichiers du noyau, https://github.com/apple-oss-distributions/xnu
/// </summary>
internal sealed class MacFile : IUnixFile
{
    private const string Library = "/usr/lib/libSystem.dylib";
    private const int NonBlocking = 0x4, OnlyFolder = 0x100000, CloseOnExec = 0x1000000, NoLinkAtAll = 0x20000000;
    private const int SetLease = 106, WriteLease = 3, NoLease = 2, NeverReplace = 4;

    private static readonly bool Arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    public static SafeFileHandle OpenFolder(string path)
    {
        if (!path.StartsWith('/') || Path.GetFullPath(path) != path) throw new SafetyException(string.Format(Messages.PathRefused, path));
        return Check(open(path, OnlyFolder | CloseOnExec | NoLinkAtAll), path);
    }

    public static SafeFileHandle OpenFile(SafeFileHandle folder, string name) => Check(openat(folder, name, NonBlocking | CloseOnExec | NoLinkAtAll), name);

    private static SafeFileHandle Check(int descriptor, string path) =>
        descriptor >= 0 ? new(descriptor, ownsHandle: true) : throw Failure(Marshal.GetLastPInvokeError(), path);

    public static UnixFileInfo Read(SafeFileHandle handle)
    {
        Status s;
        if ((Arm ? fstat(handle, out s) : fstat64(handle, out s)) != 0) throw Failure(Marshal.GetLastPInvokeError(), "");
        return new(string.Create(CultureInfo.InvariantCulture, $"{s.Inode}:{s.Birth.Seconds}.{s.Birth.Nanoseconds}"), s.Device.ToString(CultureInfo.InvariantCulture), s.Size,
            DateTime.UnixEpoch.AddSeconds(s.Modified.Seconds).AddTicks(s.Modified.Nanoseconds / 100), s.Owner, (s.Mode & 0xF000) == 0x8000);
    }

    /// <summary>Comme sous Linux : le noyau n'accorde un « bail » en écriture que si aucun autre programme ne tient le fichier.</summary>
    public static void Claim(SafeFileHandle file, string path)
    {
        if (Lease(file, WriteLease) == 0) return;
        var error = Marshal.GetLastPInvokeError();
        throw error is 35 or 16 ? new SafetyException(string.Format(Messages.PathInUse, path)) : Failure(error, path); // EAGAIN, EBUSY
    }

    public static void Move(SafeFileHandle file, SafeFileHandle from, string name, SafeFileHandle to, string newName)
    {
        if (renameatx_np(from, name, to, newName, NeverReplace) != 0) throw Failure(Marshal.GetLastPInvokeError(), newName);
        _ = Lease(file, NoLease); // à rendre avant de rouvrir le fichier pour le contrôler
        using var moved = OpenFile(to, newName);
        if (Read(moved).Id == Read(file).Id) return;
        _ = renameatx_np(to, newName, from, name, NeverReplace); // remplacé juste avant le déplacement : l'intrus retourne à sa place
        throw new SafetyException(Messages.FileChanged);
    }

    public static void Delete(SafeFileHandle folder, string name)
    {
        if (unlinkat(folder, name, 0) != 0) throw Failure(Marshal.GetLastPInvokeError(), name);
    }

    public static string Resolve(string folder)
    {
        var buffer = new byte[1024]; // PATH_MAX
        return realpath(folder, buffer) == 0 ? folder : Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0));
    }

    public static uint User() => geteuid();

    /// <summary>fcntl a un nombre variable d'arguments : sur puce Apple, ils passent par la pile, donc après les huit registres.</summary>
    private static int Lease(SafeFileHandle file, int lease) =>
        Arm ? fcntl(file, SetLease, 0, 0, 0, 0, 0, 0, lease) : fcntl(file, SetLease, lease);

    private static Exception Failure(int code, string path) => code switch
    {
        2 => new SafetyException(string.Format(Messages.PathMissing, path)),
        1 or 13 => new SafetyException(string.Format(Messages.PathDenied, path)), // EPERM : protection de la vie privée de macOS
        17 => new SafetyException(string.Format(Messages.PathExists, path)),
        18 => new SafetyException(Messages.PathVolume),
        20 or 62 => new SafetyException(string.Format(Messages.PathLink, path)),
        _ => new Win32Exception(code),
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct Moment { public long Seconds, Nanoseconds; }

    [StructLayout(LayoutKind.Explicit, Size = 144)]
    private struct Status
    {
        [FieldOffset(0)] public int Device;
        [FieldOffset(4)] public ushort Mode;
        [FieldOffset(8)] public ulong Inode;
        [FieldOffset(16)] public uint Owner;
        [FieldOffset(48)] public Moment Modified;
        [FieldOffset(80)] public Moment Birth;
        [FieldOffset(96)] public long Size;
    }

    [DllImport(Library, SetLastError = true)] private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport(Library, SetLastError = true)] private static extern int openat(SafeFileHandle folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport(Library, SetLastError = true)] private static extern int fstat(SafeFileHandle file, out Status status);
    [DllImport(Library, SetLastError = true, EntryPoint = "fstat$INODE64")] private static extern int fstat64(SafeFileHandle file, out Status status);
    [DllImport(Library, SetLastError = true)] private static extern int fcntl(SafeFileHandle file, int command, nint argument);
    [DllImport(Library, SetLastError = true)] private static extern int fcntl(SafeFileHandle file, int command, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7, nint argument);
    [DllImport(Library, SetLastError = true)] private static extern int renameatx_np(SafeFileHandle from, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, SafeFileHandle to, [MarshalAs(UnmanagedType.LPUTF8Str)] string newName, uint flags);
    [DllImport(Library, SetLastError = true)] private static extern int unlinkat(SafeFileHandle folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags);
    [DllImport(Library)] private static extern nint realpath([MarshalAs(UnmanagedType.LPUTF8Str)] string path, byte[] buffer);
    [DllImport(Library)] private static extern uint geteuid();
}
