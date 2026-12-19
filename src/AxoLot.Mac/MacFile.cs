using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using AxoLot.Core;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Mac;

/// <summary>
/// Fichiers ouverts sans jamais traverser de lien, puis déplacés par leur dossier ouvert : le fichier contrôlé est le fichier déplacé.
/// Sources : pages de manuel open(2), rename(2) et stat(2), et libproc, la bibliothèque de lsof : https://github.com/apple-oss-distributions/xnu/blob/main/bsd/sys/proc_info.h
/// </summary>
internal sealed class MacFile : IUnixFile
{
    private const string Library = "/usr/lib/libSystem.dylib";
    private const int NonBlocking = 0x4, OnlyFolder = 0x100000, CloseOnExec = 0x1000000, NoLinkAtAll = 0x20000000;
    private const int NeverReplace = 4;
    private const int AllProcesses = 1, ListFiles = 1, FileOnDisk = 1, FileDetails = 1, DetailsSize = 176;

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
        var s = Stat(handle);
        return new(string.Create(CultureInfo.InvariantCulture, $"{s.Inode}:{s.Birth.Seconds}.{s.Birth.Nanoseconds}"), s.Device.ToString(CultureInfo.InvariantCulture), s.Size,
            DateTime.UnixEpoch.AddSeconds(s.Modified.Seconds).AddTicks(s.Modified.Nanoseconds / 100), s.Owner, (s.Mode & 0xF000) == 0x8000);
    }

    private static Status Stat(SafeFileHandle handle) =>
        (Arm ? fstat(handle, out var s) : fstat64(handle, out s)) == 0 ? s : throw Failure(Marshal.GetLastPInvokeError(), "");

    /// <summary>
    /// Refuse un fichier ouvert par un autre programme. Les baux du noyau, utilisés sous Linux, demandent ici une autorisation réservée à Apple.
    /// Un fichier ouvert juste après ce contrôle est quand même déplacé : son programme garde son accès, et l'annulation le remet.
    /// </summary>
    public static void Claim(SafeFileHandle file, string path)
    {
        var status = Stat(file);
        var id = (status.Device, status.Inode);
        // Le programme vient peut-être de refermer le fichier : nouveau relevé avant de refuser.
        if (OpenFiles(maxAge: 250).Contains(id) && OpenFiles(maxAge: 0).Contains(id)) throw new SafetyException(string.Format(Messages.PathInUse, path));
    }

    private static readonly Lock Gate = new();
    private static HashSet<(int, ulong)> _open = [];
    private static long _openAt = long.MinValue;

    /// <summary>
    /// Fichiers ouverts par les autres programmes que ce compte a le droit de lire. Le relevé sert un quart de seconde : le refaire pour chaque fichier serait trop lent.
    /// ponytail: un fichier seulement projeté en mémoire n'y est pas ; ajouter PROC_PIDREGIONPATHINFO si un programme en souffre.
    /// </summary>
    private static HashSet<(int Device, ulong Inode)> OpenFiles(int maxAge)
    {
        lock (Gate)
        {
            if (_openAt != long.MinValue && Environment.TickCount64 - _openAt < maxAge) return _open;
            var processes = new int[16384];
            var count = proc_listpids(AllProcesses, 0, processes, processes.Length * sizeof(int)) / sizeof(int);
            if (count <= 0) throw new Win32Exception(Marshal.GetLastPInvokeError()); // sans relevé, rien n'est déplacé
            var found = new HashSet<(int, ulong)>();
            var files = new byte[8 * 1024];
            var details = new byte[DetailsSize];
            foreach (var process in processes.Take(count))
            {
                if (process <= 0 || process == Environment.ProcessId) continue;
                int size;
                while ((size = proc_pidinfo(process, ListFiles, 0, files, files.Length)) == files.Length) files = new byte[files.Length * 2];
                for (var at = 0; at + 8 <= size; at += 8)
                {
                    if (BitConverter.ToUInt32(files, at + 4) != FileOnDisk) continue;
                    // Volume et numéro de fichier, après les 24 octets de proc_fileinfo.
                    if (proc_pidfdinfo(process, BitConverter.ToInt32(files, at), FileDetails, details, DetailsSize) == DetailsSize)
                        found.Add((BitConverter.ToInt32(details, 24), BitConverter.ToUInt64(details, 32)));
                }
            }
            (_open, _openAt) = (found, Environment.TickCount64);
            return found;
        }
    }

    public static void Move(SafeFileHandle file, SafeFileHandle from, string name, SafeFileHandle to, string newName)
    {
        if (renameatx_np(from, name, to, newName, NeverReplace) != 0) throw Failure(Marshal.GetLastPInvokeError(), newName);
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
    [DllImport(Library, SetLastError = true)] private static extern int proc_listpids(uint type, uint detail, int[] buffer, int size);
    [DllImport(Library)] private static extern int proc_pidinfo(int process, int flavor, ulong argument, byte[] buffer, int size);
    [DllImport(Library)] private static extern int proc_pidfdinfo(int process, int file, int flavor, byte[] buffer, int size);
    [DllImport(Library, SetLastError = true)] private static extern int renameatx_np(SafeFileHandle from, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, SafeFileHandle to, [MarshalAs(UnmanagedType.LPUTF8Str)] string newName, uint flags);
    [DllImport(Library, SetLastError = true)] private static extern int unlinkat(SafeFileHandle folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags);
    [DllImport(Library)] private static extern nint realpath([MarshalAs(UnmanagedType.LPUTF8Str)] string path, byte[] buffer);
    [DllImport(Library)] private static extern uint geteuid();
}
