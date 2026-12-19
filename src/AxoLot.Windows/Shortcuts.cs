using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using AxoLot.Core;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Windows;

/// <param name="File">Fichier ou dossier que le raccourci désigne et qui n'existe plus.</param>
/// <param name="Admin">Commun à tous les comptes : demande les droits admin.</param>
public sealed record BrokenShortcut(string Path, string File, bool Admin);

/// <summary>
/// Raccourcis du Bureau et du menu Démarrer dont la cible a disparu. Le fichier .lnk est lu directement, sans passer par l'Explorateur :
/// rien n'est ouvert, cherché ni modifié, même dans le processus admin. Au moindre doute, le raccourci n'est pas proposé.
/// </summary>
public static class Shortcuts
{
    public const string Source = "https://learn.microsoft.com/openspecs/windows_protocols/ms-shllink/16cb4ca1-9339-4d0c-a68d-bf1d6cc0f943";
    private const int MaxSize = 1 << 20;

    internal static string[] UserZones { get; } = Folders(Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.StartMenu);
    internal static string[] AdminZones { get; } = Folders(Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.CommonStartMenu);

    private static string[] Folders(params Environment.SpecialFolder[] folders) => [.. folders.Select(Environment.GetFolderPath).Where(f => f.Length > 0)];

    public static List<BrokenShortcut> Find() => [.. Find(UserZones, admin: false), .. Find(AdminZones, admin: true)];

    internal static IEnumerable<BrokenShortcut> Find(string[] zones, bool admin) =>
        from zone in zones
        where Directory.Exists(zone)
        from file in Directory.EnumerateFiles(zone, "*.lnk", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = Duplicates.Skipped, IgnoreInaccessible = true })
        let target = Missing(file)
        where target is not null
        select new BrokenShortcut(file, target, admin);

    /// <returns>La cible disparue, ou null si le raccourci sert encore ou si un doute existe.</returns>
    internal static string? Missing(string shortcut)
    {
        try
        {
            if (!shortcut.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || new FileInfo(shortcut).Length > MaxSize) return null;
            var targets = Targets(File.ReadAllBytes(shortcut), out var id);
            return targets.Count > 0 && targets.TrueForAll(RegistryOrphans.IsGone) && !Moved(id) ? targets[0] : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; } // illisible ou abîmé : non proposé
    }

    /// <summary>Chemins écrits dans le raccourci, selon la spécification MS-SHLLINK. Vide si l'un d'eux ne se lit pas avec certitude.</summary>
    /// <param name="id">Identifiant de la cible, que Windows utilise pour la retrouver après un déplacement.</param>
    internal static List<string> Targets(ReadOnlySpan<byte> file, out Guid id)
    {
        id = default;
        const int hasIdList = 0x1, hasLinkInfo = 0x2, unicode = 0x80, ignoreLinkInfo = 0x100, hasExpandable = 0x200, installer = 0x1000;
        if (Number(file, 0) != 0x4C) return [];
        var flags = Number(file, 20);
        // Sans chemin écrit, la cible est une application du Store ou un élément de Windows. Avec Windows Installer, il la répare lui-même.
        if ((flags & hasLinkInfo) == 0 || (flags & (ignoreLinkInfo | installer)) != 0) return [];
        var at = 0x4C;
        if ((flags & hasIdList) != 0) at += 2 + BinaryPrimitives.ReadUInt16LittleEndian(file[at..]);

        var info = file.Slice(at, Number(file, at));
        if ((Number(info, 8) & 1) == 0) return []; // dossier partagé sur le réseau
        var wide = Number(info, 4) >= 0x24;
        var path = wide ? Wide(info[Number(info, 28)..]) + Wide(info[Number(info, 32)..]) : Ansi(info[Number(info, 16)..]) + Ansi(info[Number(info, 24)..]);
        List<string> targets = [path];
        at += info.Length;

        for (var text = 0x4; text <= 0x40; text <<= 1) // nom, chemin relatif, dossier de travail, arguments, icône
            if ((flags & text) != 0) at += 2 + BinaryPrimitives.ReadUInt16LittleEndian(file[at..]) * ((flags & unicode) != 0 ? 2 : 1);

        while (at + 8 <= file.Length && Number(file, at) is >= 8 and var size)
        {
            var block = file.Slice(at, size);
            switch ((uint)Number(block, 4))
            {
                case 0xA0000001: targets.Add(Environment.ExpandEnvironmentVariables(Wide(block[268..]))); break; // même cible, avec %variables%
                case 0xA0000003: id = new(block.Slice(48, 16)); break; // volume (32), puis fichier (48)
            }
            at += size;
        }
        // Un chemin à variables annoncé mais absent laisse un doute.
        return (flags & hasExpandable) != 0 && targets.Count == 1 ? [] : targets;
    }

    private static int Number(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data[at..]);

    private static string Wide(ReadOnlySpan<byte> data)
    {
        var text = MemoryMarshal.Cast<byte, char>(data);
        return new(text[..text.IndexOf('\0')]);
    }

    /// <summary>
    /// Page de code de Windows, celle qu'il emploie pour écrire ce champ.
    /// ponytail: un raccourci accentué copié depuis un PC d'une autre langue serait mal lu ; à comparer au chemin relatif, en Unicode, si cela arrive.
    /// </summary>
    private static string Ansi(ReadOnlySpan<byte> data)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(0).GetString(data[..data.IndexOf((byte)0)]);
    }

    /// <summary>Vrai si Windows connaît encore la cible sous un autre nom : le raccourci marche toujours.</summary>
    private static bool Moved(Guid id)
    {
        if (id == default) return false;
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            using var volume = CreateFileW(drive.Name, 0, 7, 0, 3, 0x02000000, 0);
            if (volume.IsInvalid) continue;
            var descriptor = new ObjectId { Size = Marshal.SizeOf<ObjectId>(), Type = 1, Id = id };
            using var file = OpenFileById(volume, ref descriptor, 0, 7, 0, 0x02000000);
            if (!file.IsInvalid) return true;
        }
        return false;
    }

    /// <summary>FILE_ID_DESCRIPTOR : son union est alignée sur 8 octets.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct ObjectId
    {
        [FieldOffset(0)] public int Size;
        [FieldOffset(4)] public int Type;
        [FieldOffset(8)] public Guid Id;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32", SetLastError = true)]
    private static extern SafeFileHandle OpenFileById(SafeFileHandle volume, ref ObjectId id, uint access, uint share, nint security, uint flags);
}
