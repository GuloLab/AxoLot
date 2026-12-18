using System.Runtime.InteropServices;
using AxoLot.Core;
using AxoLot.Windows;
using Microsoft.Win32;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Clé de registre et dossier factices : jamais les données de l'utilisateur.</summary>
public sealed class RegistryShredTests : IDisposable
{
    private const string Windows = @"Microsoft\Windows\CurrentVersion\";

    private readonly string _root = Directory.CreateTempSubdirectory("axolot").FullName;
    private readonly string _software = $@"Software\AxoLot.Tests.{Guid.NewGuid():N}";
    private readonly SafetyEngine _engine;

    public RegistryShredTests()
    {
        WindowsSafety.UseWindowsSqlite();
        _engine = new(Path.Combine(_root, "donnees"), [new RegistryEntryHandler(admin: false, _software), new ShredHandler([])]);
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_software, throwOnMissingSubKey: false);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_root, true);
    }

    private void Set(string path, string? name, object value, RegistryValueKind kind = RegistryValueKind.Unknown)
    {
        using var key = Registry.CurrentUser.CreateSubKey($@"{_software}\{path}");
        key.SetValue(name, value, kind);
    }

    private static ActionRequest Remove(string target) => new(ActionKind.RemoveRegistryEntry, target, null, "", Risk.Medium, "");

    private static ActionRequest Shred(string path) => new(ActionKind.ShredFile, path, null, "", Risk.High, "");

    [Fact]
    public void Seules_les_entrees_orphelines_sont_trouvees()
    {
        var gone = Path.Combine(_root, "parti", "app.exe");
        var here = Environment.ProcessPath!;
        Set(Windows + @"App Paths\parti.exe", null, gone);
        Set(Windows + @"App Paths\present.exe", null, here);
        Set(Windows + "Run", "parti", $"\"{gone}\" --fond");
        Set(Windows + "Run", "present", $"\"{here}\"");
        Set(Windows + "Run", "debranche", @"Q:\app.exe"); // lecteur absent
        Set(Windows + "Run", "reseau", @"\\serveur\app.exe");
        Set(Windows + "Run", "systeme", @"C:\Windows\System32\absent-axolot.exe");
        Set(Windows + "Run", "seul", "rundll32.exe absent.dll");
        Set(Windows + "Run", "variable", @"%ABSENTE_AXOLOT%\app.exe");
        Set(Windows + @"Uninstall\parti", "DisplayName", "Parti");
        Set(Windows + @"Uninstall\parti", "UninstallString", gone);
        Set(Windows + @"Uninstall\dossier", "UninstallString", gone);
        Set(Windows + @"Uninstall\dossier", "InstallLocation", _root); // le programme est encore là
        Set(Windows + @"Uninstall\msi", "UninstallString", gone);
        Set(Windows + @"Uninstall\msi", "WindowsInstaller", 1);
        Set(@"Classes\Applications\a.exe\shell\open\command", null, gone);
        Set(@"Classes\Applications\b.exe\shell\open\command", null, gone);
        Set(@"Classes\Applications\b.exe\shell\edit\command", null, here); // une commande marche encore

        var found = RegistryOrphans.Find(_software);
        Assert.Equal(["Parti", "a.exe", "parti", "parti.exe"], found.Select(o => o.Name).Order(StringComparer.Ordinal));
        Assert.All(found, o => Assert.False(o.Admin));
    }

    [Fact]
    public void Un_lien_sur_le_chemin_laisse_un_doute()
    {
        var link = Path.Combine(_root, "lien");
        using (var made = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", "/J", link, Path.Combine(_root, "absent")]) { CreateNoWindow = true })!) made.WaitForExit();
        Assert.True(File.GetAttributes(link).HasFlag(FileAttributes.ReparsePoint));
        Assert.False(RegistryOrphans.IsGone(Path.Combine(link, "app.exe")));
        Directory.Delete(link);
        Assert.True(RegistryOrphans.IsGone(Path.Combine(link, "app.exe")));
    }

    [Fact]
    public void Entree_retiree_puis_remise_a_l_identique()
    {
        var entry = Windows + @"Uninstall\parti";
        Set(entry, "UninstallString", Path.Combine(_root, "parti.exe"));
        Set(entry, "Variable", @"%TEMP%\x", RegistryValueKind.ExpandString);
        Set(entry, "Nombre", -1);
        Set(entry, "Long", long.MinValue, RegistryValueKind.QWord);
        Set(entry, "Octets", new byte[] { 0, 255 });
        Set(entry, "Liste", new[] { "a", "b" });
        Set(entry + @"\sous\fond", null, "texte");
        RegistryKey? Open(string path = "") => Registry.CurrentUser.OpenSubKey($@"{_software}\{entry}{path}");

        var result = _engine.Execute(_engine.Preview([Remove($@"HKCU\{_software}\{entry}")]).Confirm())[0];
        Assert.Equal((ActionState.Verified, null), (result.State, result.Error));
        Assert.Null(Open());
        Assert.Equal(ActionState.Undone, _engine.Undo([result.Id])[0].State); // le moteur compare alors tout le contenu
        using (var back = Open()!)
        {
            Assert.Equal(@"%TEMP%\x", back.GetValue("Variable", null, RegistryValueOptions.DoNotExpandEnvironmentNames));
            Assert.Equal((RegistryValueKind.QWord, RegistryValueKind.DWord), (back.GetValueKind("Long"), back.GetValueKind("Nombre")));
            Assert.Equal([0, 255], (byte[])back.GetValue("Octets")!);
        }
        using (var sub = Open(@"\sous\fond")) Assert.Equal("texte", sub?.GetValue(null));

        // Le programme revient entre l'aperçu et l'action : rien n'est retiré.
        var plan = _engine.Preview([Remove($@"HKCU\{_software}\{entry}")]);
        File.WriteAllText(Path.Combine(_root, "parti.exe"), "");
        Assert.Equal(ActionState.Abandoned, _engine.Execute(plan.Confirm())[0].State);
        using (var kept = Open()) Assert.NotNull(kept);
    }

    [Fact]
    public void Cibles_hors_liste_refusees()
    {
        string[] targets =
        [
            $@"HKCU\{_software}", $@"HKCU\{_software}\{Windows}Uninstall", $@"HKCU\{_software}\{Windows}Uninstall\", $@"HKCU\{_software}\{Windows}Uninstall\a\b",
            $@"HKCU\{_software}\{Windows}Run\x", $@"HKCU\{_software}\{Windows}Run|", @"HKCU\Software\Microsoft|x", $@"HKLM64\{_software}\{Windows}Uninstall\x",
        ];
        Assert.All(_engine.Preview(targets.Select(Remove)).Items, i => Assert.NotNull(i.Refusal));
    }

    [Fact]
    public void Broyeur_remplace_tout_le_contenu_puis_supprime()
    {
        var path = Path.Combine(_root, "secret.bin");
        File.WriteAllBytes(path, new byte[3_000_001]);
        var steps = new List<int>();
        using (var file = File.OpenHandle(path, access: FileAccess.Write)) ShredHandler.Overwrite(file, 3_000_001, steps.Add);
        var now = File.ReadAllBytes(path);
        Assert.Equal((3_002_368, 100), (now.Length, steps[^1])); // jusqu'au bout du dernier bloc de 4 Ko
        Assert.DoesNotContain(now.Chunk(64), part => part.All(b => b == 0));

        var result = _engine.Execute(_engine.Preview([Shred(path)]).Confirm())[0];
        Assert.Equal((ActionState.Verified, null, false), (result.State, result.Error, result.CanUndo));
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Fact]
    public void Broyeur_refuse_ce_qu_il_ne_peut_pas_ecraser()
    {
        string New(string name)
        {
            var path = Path.Combine(_root, name);
            File.WriteAllText(path, "contenu");
            return path;
        }
        var (locked, linked, used) = (New("lecture"), New("lie"), New("utilise"));
        File.SetAttributes(locked, FileAttributes.ReadOnly);
        Assert.True(CreateHardLinkW(linked + "2", linked, 0));
        Assert.All(_engine.Preview(new[] { locked, linked, _root }.Select(Shred)).Items, i => Assert.NotNull(i.Refusal));
        File.SetAttributes(locked, FileAttributes.Normal);
        // Zones interdites de l'application réelle : Windows et AppData, où se trouve ce dossier temporaire.
        Assert.All(new[] { Path.Combine(Environment.SystemDirectory, "notepad.exe"), used }, p => Assert.Throws<SafetyException>(() => new ShredHandler().Capture(Shred(p))));

        using (File.Open(used, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            Assert.Equal(ActionState.Failed, _engine.Execute(_engine.Preview([Shred(used)]).Confirm())[0].State);
        Assert.Equal("contenu", File.ReadAllText(used));
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern bool CreateHardLinkW(string link, string file, nint security);
}
