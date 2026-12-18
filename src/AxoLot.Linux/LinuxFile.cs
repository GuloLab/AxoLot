using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using AxoLot.Core;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Linux;

/// <summary>
/// Fichiers ouverts sans jamais traverser de lien, puis déplacés par leur dossier ouvert : le fichier contrôlé est le fichier déplacé.
/// Sources : openat2(2), renameat2(2), statx(2) et fcntl(2), https://man7.org/linux/man-pages/
/// </summary>
internal static class LinuxFile
{
    // ponytail: valeurs de x86-64, seule cible livrée ; O_DIRECTORY et O_NOFOLLOW changent sur ARM64.
    private const int CurrentFolder = -100, NonBlocking = 0x800, OnlyFolder = 0x10000, NoFollow = 0x20000, CloseOnExec = 0x80000, PathOnly = 0x200000;
    private const int NoSuchFile = 2, Again = 11, Denied = 13, Exists = 17, OtherVolume = 18, NotFolder = 20, TooManyLinks = 40;
    private const long OpenAt2 = 437;

    /// <param name="Id">Numéro et date de création du fichier : conservés par un déplacement. Le numéro du volume change parfois au redémarrage, il n'y est pas.</param>
    public sealed record Info(string Id, string Volume, long Size, DateTime LastWriteUtc, uint Owner, bool IsFile);

    public static SafeFileHandle OpenFolder(string path)
    {
        if (!path.StartsWith('/') || Path.GetFullPath(path) != path) throw new SafetyException(string.Format(Messages.PathRefused, path));
        return Open(null, path, PathOnly | OnlyFolder | CloseOnExec);
    }

    public static SafeFileHandle OpenFile(SafeFileHandle folder, string name) => Open(folder, name, NoFollow | NonBlocking | CloseOnExec);

    private static SafeFileHandle Open(SafeFileHandle? folder, string path, int flags)
    {
        var how = new OpenHow { Flags = (ulong)flags, Resolve = 0x06 }; // ni lien symbolique, ni lien magique de /proc
        var descriptor = syscall(OpenAt2, folder is null ? CurrentFolder : (int)folder.DangerousGetHandle(), path, ref how, (nuint)Marshal.SizeOf<OpenHow>());
        var error = Marshal.GetLastPInvokeError();
        GC.KeepAlive(folder);
        return descriptor >= 0 ? new((nint)descriptor, ownsHandle: true) : throw Failure(error, path);
    }

    public static Info Read(SafeFileHandle handle)
    {
        if (statx(handle, "", 0x1000, 0xFFF, out var s) != 0) throw Failure(Marshal.GetLastPInvokeError(), "");
        return new(string.Create(CultureInfo.InvariantCulture, $"{s.Inode}:{s.Birth.Seconds}.{s.Birth.Nanoseconds}"), $"{s.Major}:{s.Minor}", (long)s.Size,
            DateTime.UnixEpoch.AddSeconds(s.Modified.Seconds).AddTicks(s.Modified.Nanoseconds / 100), s.Owner, (s.Mode & 0xF000) == 0x8000);
    }

    /// <summary>
    /// Refuse un fichier ouvert ou projeté en mémoire par un programme : le noyau n'accorde un « bail » en écriture que si personne d'autre ne le tient.
    /// Le bail dure jusqu'à la fermeture. Un programme qui ouvre le fichier pendant ce temps attend simplement.
    /// </summary>
    public static void Claim(SafeFileHandle file, string path)
    {
        fcntl(file, 10, 23); // F_SETSIG, SIGURG : ignoré par défaut, alors que le signal d'origine arrêterait AxoLot
        if (fcntl(file, 1024, 1) == 0) return; // F_SETLEASE, F_WRLCK
        var error = Marshal.GetLastPInvokeError();
        throw error == Again ? new SafetyException(string.Format(Messages.PathInUse, path)) : Failure(error, path);
    }

    /// <summary>Déplace sans jamais remplacer, puis contrôle que le fichier arrivé est bien celui qui était ouvert.</summary>
    public static void Move(SafeFileHandle file, SafeFileHandle from, string name, SafeFileHandle to, string newName)
    {
        // Le bail doit être rendu avant de rouvrir le fichier pour le contrôler.
        if (renameat2(from, name, to, newName, 1) != 0) throw Failure(Marshal.GetLastPInvokeError(), newName);
        fcntl(file, 1024, 2); // F_UNLCK
        using var moved = OpenFile(to, newName);
        if (Read(moved).Id == Read(file).Id) return;
        _ = renameat2(to, newName, from, name, 1); // remplacé juste avant le déplacement : l'intrus retourne à sa place
        throw new SafetyException(Messages.FileChanged);
    }

    public static void Delete(SafeFileHandle folder, string name)
    {
        if (unlinkat(folder, name, 0) != 0) throw Failure(Marshal.GetLastPInvokeError(), name);
    }

    /// <summary>Chemin réel d'un dossier existant. Un dossier absent garde son nom.</summary>
    public static string Resolve(string folder)
    {
        var buffer = realpath(folder, 0);
        if (buffer == 0) return folder;
        try { return Marshal.PtrToStringUTF8(buffer)!; }
        finally { free(buffer); }
    }

    private static Exception Failure(int code, string path) => code switch
    {
        NoSuchFile => new SafetyException(string.Format(Messages.PathMissing, path)),
        Denied => new SafetyException(string.Format(Messages.PathDenied, path)),
        Exists => new SafetyException(string.Format(Messages.PathExists, path)),
        OtherVolume => new SafetyException(Messages.PathVolume),
        TooManyLinks or NotFolder => new SafetyException(string.Format(Messages.PathLink, path)),
        _ => new Win32Exception(code),
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct OpenHow { public ulong Flags, Mode, Resolve; }

    [StructLayout(LayoutKind.Sequential, Size = 16)]
    private struct Moment { public long Seconds; public uint Nanoseconds; }

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Status
    {
        [FieldOffset(20)] public uint Owner;
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(40)] public ulong Size;
        [FieldOffset(80)] public Moment Birth;
        [FieldOffset(112)] public Moment Modified;
        [FieldOffset(136)] public uint Major;
        [FieldOffset(140)] public uint Minor;
    }

    [DllImport("libc", SetLastError = true)]
    private static extern long syscall(long number, int folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, ref OpenHow how, nuint size);

    [DllImport("libc", SetLastError = true)]
    private static extern int statx(SafeFileHandle folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, out Status status);

    [DllImport("libc", SetLastError = true)]
    private static extern int fcntl(SafeFileHandle file, int command, int argument);

    [DllImport("libc", SetLastError = true)]
    private static extern int renameat2(SafeFileHandle from, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, SafeFileHandle to, [MarshalAs(UnmanagedType.LPUTF8Str)] string newName, uint flags);

    [DllImport("libc", SetLastError = true)]
    private static extern int unlinkat(SafeFileHandle folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags);

    [DllImport("libc")]
    private static extern nint realpath([MarshalAs(UnmanagedType.LPUTF8Str)] string path, nint buffer);

    [DllImport("libc")]
    private static extern void free(nint buffer);

    [DllImport("libc")]
    internal static extern uint geteuid();
}
