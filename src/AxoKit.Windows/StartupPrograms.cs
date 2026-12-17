using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using AxoKit.Core;
using Microsoft.Win32;

namespace AxoKit.Windows;

public enum SignatureState { Unknown, Valid, Missing, Invalid }

/// <param name="Admin">Concerne tous les comptes : la changer demande une autorisation.</param>
/// <param name="File">Programme lancé, ou null s'il n'a pas pu être identifié.</param>
/// <param name="Publisher">Éditeur certifié si la signature est valide, sinon celui que le fichier déclare.</param>
public sealed record StartupProgram(string Name, string Command, string? File, bool FileExists, string? Publisher,
    SignatureState Signature, bool Enabled, bool Admin, string StateTarget)
{
    /// <summary>Change le même interrupteur que le Gestionnaire des tâches. L'entrée elle-même n'est jamais touchée.</summary>
    public ActionRequest Toggle(string description, string source)
    {
        // 02 : activé. 03 : désactivé, suivi de la date. Douze octets au total.
        var data = new byte[12];
        data[0] = (byte)(Enabled ? 3 : 2);
        if (Enabled) BitConverter.TryWriteBytes(data.AsSpan(4), DateTime.UtcNow.ToFileTimeUtc());
        return new(ActionKind.SetRegistryValue, StateTarget,
            JsonSerializer.Serialize(new RegistryData(RegistryValueKind.Binary, [Convert.ToHexString(data)])), description, Risk.Low, source);
    }
}

/// <summary>Lecture des programmes lancés à l'ouverture de session. Ne modifie rien.</summary>
public static partial class StartupPrograms
{
    private const string CurrentVersion = @"Software\Microsoft\Windows\CurrentVersion";

    public static List<StartupProgram> Read()
    {
        var list = new List<StartupProgram>();
        FromKey(list, "HKCU", $@"{CurrentVersion}\Run", "Run");
        FromKey(list, "HKLM", $@"{CurrentVersion}\Run", "Run");
        FromKey(list, "HKLM", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32");
        FromFolder(list, "HKCU", Environment.SpecialFolder.Startup);
        FromFolder(list, "HKLM", Environment.SpecialFolder.CommonStartup);
        return [.. list.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Un nombre impair en premier octet veut dire « désactivé ». Aucune valeur : activé.</summary>
    internal static bool IsEnabled(object? state) => state is not byte[] { Length: > 0 } bytes || (bytes[0] & 1) == 0;

    /// <summary>Extrait le programme d'une commande, avec ou sans guillemets.</summary>
    internal static string? Executable(string command, Func<string, bool> exists)
    {
        var text = Environment.ExpandEnvironmentVariables(command).Trim();
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            return end > 1 ? text[1..end] : null;
        }
        // Sans guillemets, « C:\Program Files\App\app.exe -x » est ambigu : le premier fichier réel est retenu, comme Windows.
        for (var i = text.IndexOf(' '); i > 0; i = text.IndexOf(' ', i + 1))
        {
            if (exists(text[..i])) return text[..i];
            if (exists(text[..i] + ".exe")) return text[..i] + ".exe";
        }
        if (exists(text)) return text;
        return ExeName().Match(text) is { Success: true } match ? match.Value : null;
    }

    [GeneratedRegex(@"^.*?\.exe\b", RegexOptions.IgnoreCase)]
    private static partial Regex ExeName();

    private static void FromKey(List<StartupProgram> list, string hive, string path, string stateKey)
    {
        using var root = RegistryKey.OpenBaseKey(hive == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = root.OpenSubKey(path);
        foreach (var name in key?.GetValueNames() ?? [])
            if (name.Length > 0 && key!.GetValue(name) is string { Length: > 0 } command)
                list.Add(Describe(root, hive, name, name, command, Executable(command, File.Exists), stateKey));
    }

    private static void FromFolder(List<StartupProgram> list, string hive, Environment.SpecialFolder special)
    {
        var folder = Environment.GetFolderPath(special);
        if (!Directory.Exists(folder)) return;
        using var root = RegistryKey.OpenBaseKey(hive == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
        foreach (var file in Directory.GetFiles(folder))
        {
            var name = Path.GetFileName(file);
            if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            var target = name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutTarget(file) : file;
            list.Add(Describe(root, hive, Path.GetFileNameWithoutExtension(file), name, target ?? file, target, "StartupFolder"));
        }
    }

    private static StartupProgram Describe(RegistryKey root, string hive, string name, string stateName, string command, string? file, string stateKey)
    {
        var approved = $@"{CurrentVersion}\Explorer\StartupApproved\{stateKey}";
        using var state = root.OpenSubKey(approved);
        // Un nom seul, comme « rundll32.exe », est cherché dans le dossier système.
        if (file is not null && !Path.IsPathFullyQualified(file)) file = Path.Combine(Environment.SystemDirectory, file);
        var exists = File.Exists(file);
        var signature = exists ? Signature.Check(file!) : SignatureState.Unknown;
        return new(name, command, file, exists, exists ? Publisher(file!, signature) : null, signature,
            IsEnabled(state?.GetValue(stateName)), hive == "HKLM", $@"{hive}\{approved}|{stateName}");
    }

    private static string? Publisher(string file, SignatureState signature)
    {
        if (signature == SignatureState.Valid && Signature.Signer(file) is { Length: > 0 } signer) return signer;
        var declared = FileVersionInfo.GetVersionInfo(file).CompanyName?.Trim();
        return string.IsNullOrEmpty(declared) ? null : declared;
    }

    private static string? ShortcutTarget(string shortcut)
    {
        object? shell = null, link = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!);
            link = ((dynamic)shell!).CreateShortcut(shortcut); // ouvre le raccourci ; rien n'est écrit sans appel à Save
            string target = ((dynamic)link!).TargetPath;
            return target.Length > 0 ? target : null;
        }
        catch (Exception e) when (e is COMException or TypeLoadException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return null; }
        finally
        {
            if (link is not null) Marshal.FinalReleaseComObject(link);
            if (shell is not null) Marshal.FinalReleaseComObject(shell);
        }
    }
}

/// <summary>Contrôle local de la signature d'un fichier, sans aucun accès réseau.</summary>
internal static class Signature
{
    private static readonly Guid GenericVerify = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    public static SignatureState Check(string file)
    {
        var path = Marshal.StringToHGlobalUni(file);
        var info = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfoData>());
        try
        {
            Marshal.StructureToPtr(new FileInfoData { Size = (uint)Marshal.SizeOf<FileInfoData>(), Path = path }, info, false);
            var data = new TrustData
            {
                Size = (uint)Marshal.SizeOf<TrustData>(),
                Ui = 2, // aucune fenêtre
                Union = 1, // un fichier
                File = info,
                Action = 1, // vérifier
                Flags = 0x1000 | 0x10, // cache local seulement, pas de contrôle de révocation en ligne
            };
            var id = GenericVerify;
            var result = (uint)WinVerifyTrust(-1, ref id, ref data);
            data.Action = 2; // libérer
            _ = WinVerifyTrust(-1, ref id, ref data);
            return result switch
            {
                0 => SignatureState.Valid,
                0x800B0100 => InCatalog(file) ? SignatureState.Valid : SignatureState.Missing, // aucune signature dans le fichier
                _ => SignatureState.Invalid,
            };
        }
        finally
        {
            Marshal.FreeHGlobal(info);
            Marshal.FreeHGlobal(path);
        }
    }

    public static string? Signer(string file)
    {
        try
        {
#pragma warning disable SYSLIB0057 // aucune autre méthode de .NET ne lit le signataire d'un programme
            using var certificate = new System.Security.Cryptography.X509Certificates.X509Certificate2(
                System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(file));
#pragma warning restore SYSLIB0057
            return certificate.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, forIssuer: false);
        }
        catch (System.Security.Cryptography.CryptographicException) { return null; } // signé par un catalogue de Windows
    }

    /// <summary>
    /// Beaucoup de fichiers de Windows sont signés par un catalogue séparé.
    /// ponytail: l'empreinte trouvée dans le magasin de catalogues suffit, seul un administrateur peut y écrire.
    /// </summary>
    private static bool InCatalog(string file)
    {
        if (!CryptCATAdminAcquireContext2(out var admin, 0, "SHA256", 0, 0)) return false;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var hash = new byte[64];
            var size = hash.Length;
            if (!CryptCATAdminCalcHashFromFileHandle2(admin, stream.SafeFileHandle, ref size, hash, 0)) return false;
            var catalog = CryptCATAdminEnumCatalogFromHash(admin, hash, size, 0, 0);
            if (catalog == 0) return false;
            CryptCATAdminReleaseCatalogContext(admin, catalog, 0);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        finally { CryptCATAdminReleaseContext(admin, 0); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoData
    {
        public uint Size;
        public nint Path, Handle, Subject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public nint Policy, Sip;
        public uint Ui, Revocation, Union;
        public nint File;
        public uint Action;
        public nint State, Url;
        public uint Flags, UiContext;
        public nint Settings;
    }

    [DllImport("wintrust"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int WinVerifyTrust(nint window, ref Guid action, ref TrustData data);

    [DllImport("wintrust", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CryptCATAdminAcquireContext2(out nint admin, nint subsystem, string algorithm, nint policy, uint flags);

    [DllImport("wintrust"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CryptCATAdminCalcHashFromFileHandle2(nint admin, SafeHandle file, ref int size, byte[] hash, uint flags);

    [DllImport("wintrust"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CryptCATAdminEnumCatalogFromHash(nint admin, byte[] hash, int size, uint flags, nint previous);

    [DllImport("wintrust"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CryptCATAdminReleaseCatalogContext(nint admin, nint catalog, uint flags);

    [DllImport("wintrust"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CryptCATAdminReleaseContext(nint admin, uint flags);
}
