using System.Diagnostics;
using AxoLot.Core;
using Xunit;

namespace AxoLot.Unix.Tests;

/// <summary>Quarantaine de Linux et de macOS, sur des dossiers factices du compte. NativeFile et NativePulse désignent ceux du système essayé.</summary>
public sealed class UnixQuarantineTests : IDisposable
{
    // Pas /tmp : souvent un autre volume, que la quarantaine refuse à raison.
    private readonly string _root = Directory.CreateDirectory(Path.Combine(NativeFile.Resolve(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), ".axolot-essais", Guid.NewGuid().ToString("N"))).FullName;
    private readonly string _data;

    public UnixQuarantineTests()
    {
        NativePulse.UseSqlite();
        _data = Path.Combine(_root, "data");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Create(string relative, string content = "contenu")
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private SafetyEngine Engine() => new(_data, [new UnixQuarantine<NativeFile>([Path.Combine(_root, "n/*/Cache")], Path.Combine(_data, "quarantine"))]);

    private static ActionRequest Clean(string path) => new(ActionKind.QuarantineFile, path, null, "essai", Risk.Low, "https://exemple.test");

    private static JournalEntry Run(SafetyEngine engine, ActionRequest request) => engine.Execute(engine.Preview([request]).Confirm())[0];

    private string Tree() => string.Join('\n', Directory.EnumerateFiles(Path.Combine(_root, "n"), "*", SearchOption.AllDirectories).Order()
        .Select(f => $"{f} {File.ReadAllText(f)} {File.GetLastWriteTimeUtc(f):O} {File.GetUnixFileMode(f)}"));

    [Fact]
    public void Nettoyage_de_masse_annule_a_l_identique_puis_purge()
    {
        for (var i = 0; i < 500; i++) Create($"n/P{i % 3}/Cache/d{i % 20}/{i}.bin", "n" + i);
        File.SetUnixFileMode(Create("n/P1/Cache/Mixte", "x"), UnixFileMode.UserRead);
        Create(OperatingSystem.IsMacOS() ? "n/P1/Cache/autre" : "n/P1/Cache/mixte", "casse différente"); // macOS confond les deux
        Create("n/P1/Cookies");
        var before = Tree();
        var rule = new CleaningRule("essai", "Linux", [], [], 0, [], Risk.Low, true, "https://exemple.test", "Test");
        var files = CleaningScanner.Scan(rule, [Path.Combine(_root, "n/*/Cache")], DateTime.UtcNow, TestContext.Current.CancellationToken);
        Assert.Equal(502, files.Count);

        var engine = Engine();
        var results = engine.Execute(engine.Preview(files.Select(f => Clean(f.Path))).Confirm());
        Assert.All(results, r => Assert.Equal(ActionState.Verified, r.State));
        Assert.Single(Directory.EnumerateFiles(Path.Combine(_root, "n"), "*", SearchOption.AllDirectories));

        Directory.Delete(Path.Combine(_root, "n/P2/Cache"), recursive: true); // dossier à recréer
        Assert.All(engine.Undo(results.Select(r => r.Id)), r => Assert.Equal(ActionState.Undone, r.State));
        Assert.Equal(before, Tree());

        var again = Run(engine, Clean(files[0].Path));
        Assert.Equal(ActionState.Purged, engine.Purge([again.Id]).Single().State);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_data, "quarantine")));
    }

    [Fact]
    public void Liens_hors_zone_et_objets_speciaux_refuses()
    {
        var secret = Create("prive/secret");
        Create("n/P/Cache/a");
        File.CreateSymbolicLink(Path.Combine(_root, "n/P/Cache/lien"), secret);
        Directory.CreateSymbolicLink(Path.Combine(_root, "n/P/Cache/dossier"), Path.Combine(_root, "prive"));
        Directory.CreateSymbolicLink(Path.Combine(_root, "n/Q"), Path.Combine(_root, "n/P"));
        Process.Start("/usr/bin/mkfifo", [Path.Combine(_root, "n/P/Cache/tube")]).WaitForExit();
        var plan = Engine().Preview(new[] { "n/P/Cache/lien", "n/P/Cache/dossier/secret", "n/Q/Cache/a", "n/P/Cache/tube", "prive/secret", "n/P/Cache", "n/P/Cache/../../../prive/secret" }
            .Select(p => Clean(_root + "/" + p)));
        Assert.All(plan.Items, i => Assert.NotNull(i.Refusal));
        Assert.True(File.Exists(secret));
    }

    [Fact]
    public void Fichier_tenu_par_un_programme_ou_change_laisse_en_place()
    {
        var path = Create("n/P/Cache/a");
        var engine = Engine();
        using (var reader = Process.Start("/usr/bin/tail", ["-f", path])!)
        {
            try
            {
                Thread.Sleep(500); // le temps que l'autre programme ouvre le fichier
                Assert.Equal(ActionState.Failed, Run(engine, Clean(path)).State);
            }
            finally
            {
                reader.Kill(); // oublié, il garderait la sortie des tests ouverte
                reader.WaitForExit();
            }
        }
        var plan = engine.Preview([Clean(path)]);
        File.AppendAllText(path, "suite");
        Assert.Equal(ActionState.Abandoned, engine.Execute(plan.Confirm())[0].State);
        Assert.Equal("contenusuite", File.ReadAllText(path));
        Assert.Equal(ActionState.Verified, Run(engine, Clean(path)).State);
    }

    [Fact]
    public void Annulation_ne_remplace_jamais_un_fichier_revenu()
    {
        var path = Create("n/P/Cache/a");
        var engine = Engine();
        var entry = Run(engine, Clean(path));
        File.WriteAllText(path, "nouveau");
        Assert.Equal(ActionState.Verified, engine.Undo([entry.Id]).Single().State);
        Assert.Equal("nouveau", File.ReadAllText(path));
        Assert.Single(Directory.EnumerateFiles(Path.Combine(_data, "quarantine")));
    }
}
