using System.Diagnostics;
using AxoLot.Core;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Chaque test travaille dans son propre dossier factice.</summary>
public sealed class QuarantineTests : IDisposable
{
    private readonly string _root;
    private readonly string _zone;

    public QuarantineTests()
    {
        var root = Path.Combine(Path.GetTempPath(), "AxoLot.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        _root = NativeFile.Resolve(root);
        _zone = Sandbox.Zone(_root);
        Directory.CreateDirectory(_zone);
    }

    public void Dispose()
    {
        // Liens retirés d'abord : la suppression ne doit jamais les traverser.
        foreach (var d in Directory.GetDirectories(_root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
            if (Directory.Exists(d) && File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(d);
        Directory.Delete(_root, recursive: true);
    }

    private string Create(string relative, string content = "contenu")
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static JournalEntry Quarantine(SafetyEngine engine, string path) =>
        engine.Execute(engine.Preview([Sandbox.Quarantine(path)]).Confirm()).Single();

    [Fact]
    public void Quarantaine_puis_annulation_rend_le_fichier_a_l_identique()
    {
        var file = Create(@"zone\sous\a.tmp");
        File.SetLastWriteTimeUtc(file, new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        File.SetAttributes(file, FileAttributes.ReadOnly | FileAttributes.Hidden);
        var engine = Sandbox.Engine(_root);

        var entry = Quarantine(engine, file);
        Assert.Equal(ActionState.Verified, entry.State);
        Assert.False(File.Exists(file));
        Directory.Delete(Path.GetDirectoryName(file)!); // le dossier d'origine doit être recréé

        Assert.Equal(ActionState.Undone, engine.Undo([entry.Id]).Single().State);
        Assert.Equal("contenu", File.ReadAllText(file));
        Assert.Equal(new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc), File.GetLastWriteTimeUtc(file));
        Assert.Equal(FileAttributes.ReadOnly | FileAttributes.Hidden, File.GetAttributes(file) & ~FileAttributes.Archive);
        File.SetAttributes(file, FileAttributes.Normal);
    }

    [Fact]
    public void Annulation_n_ecrase_jamais_un_nouveau_fichier()
    {
        var file = Create(@"zone\a.tmp", "ancien");
        var engine = Sandbox.Engine(_root);
        var entry = Quarantine(engine, file);
        File.WriteAllText(file, "nouveau");

        var result = engine.Undo([entry.Id]).Single();
        Assert.Equal(ActionState.Verified, result.State);
        Assert.NotNull(result.Error);
        Assert.Equal("nouveau", File.ReadAllText(file));
        Assert.Equal("ancien", File.ReadAllText(entry.Backup!));

        File.Delete(file);
        Assert.Equal(ActionState.Undone, engine.Undo([entry.Id]).Single().State);
        Assert.Equal("ancien", File.ReadAllText(file));
    }

    [Fact]
    public void Purge_detruit_la_sauvegarde_meme_en_lecture_seule()
    {
        var file = Create(@"zone\a.tmp");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        var engine = Sandbox.Engine(_root);
        var entry = Quarantine(engine, file);

        Assert.Equal(ActionState.Purged, engine.Purge([entry.Id]).Single().State);
        Assert.False(File.Exists(entry.Backup));
        Assert.Empty(engine.Undo([entry.Id]));
    }

    [Fact]
    public void Chemins_pieges_refuses_et_journalises()
    {
        var outside = Create(@"dehors\precieux.txt");
        Create(@"zone\a.tmp");
        Create(@"zone-voisine\b.tmp");
        Junction(Path.Combine(_zone, "jonction"), Path.GetDirectoryName(outside)!);
        string[] traps =
        [
            outside,
            _zone,
            Path.Combine(_root, "zone-voisine", "b.tmp"),
            _zone + @"\..\dehors\precieux.txt",
            _zone + @"\jonction\precieux.txt",
            _zone + @"\jonction",
            _zone + @"\a.tmp:flux",
            _zone + @"\a.tmp.",
            _zone + @"\a.tmp ",
            _zone.Replace('\\', '/') + "/a.tmp",
            @"\\?\" + _zone + @"\a.tmp",
            @"\\localhost\C$\Windows\win.ini",
            @"C:\Windows\System32\drivers\etc\hosts",
            "a.tmp",
            "",
        ];
        var engine = Sandbox.Engine(_root);
        var plan = engine.Preview(traps.Select(Sandbox.Quarantine));
        Assert.All(plan.Items, i => Assert.NotNull(i.Refusal));
        Assert.All(engine.Execute(plan.Confirm()), e => Assert.Equal(ActionState.Abandoned, e.State));
        Assert.Equal(traps.Length, engine.Journal.Recent(100).Count);
        Assert.True(File.Exists(outside));
        Assert.True(File.Exists(Path.Combine(_zone, "a.tmp")));
    }

    [Fact]
    public void Dossier_protege_refuse_meme_dans_une_zone_autorisee()
    {
        var file = Create(@"zone\Documents\these.docx");
        var handler = new QuarantineHandler([_zone], Path.Combine(_root, "q"), [Path.GetDirectoryName(file)!]);
        Assert.Throws<SafetyException>(() => handler.Capture(Sandbox.Quarantine(file)));
    }

    [Fact]
    public void Dossier_remplace_par_une_jonction_apres_l_analyse()
    {
        var file = Create(@"zone\sous\a.tmp");
        var outside = Create(@"dehors\a.tmp", "précieux");
        var engine = Sandbox.Engine(_root);
        var plan = engine.Preview([Sandbox.Quarantine(file)]);
        Directory.Move(Path.GetDirectoryName(file)!, Path.Combine(_root, "ailleurs"));
        Junction(Path.GetDirectoryName(file)!, Path.GetDirectoryName(outside)!);

        Assert.Equal(ActionState.Abandoned, engine.Execute(plan.Confirm()).Single().State);
        Assert.Equal("précieux", File.ReadAllText(outside));
    }

    [Fact]
    public void Annulation_refuse_de_restaurer_a_travers_une_jonction()
    {
        var file = Create(@"zone\sous\a.tmp");
        var outside = Path.Combine(_root, "dehors");
        Directory.CreateDirectory(outside);
        var engine = Sandbox.Engine(_root);
        var entry = Quarantine(engine, file);
        Directory.Delete(Path.GetDirectoryName(file)!);
        Junction(Path.GetDirectoryName(file)!, outside);

        Assert.Equal(ActionState.Verified, engine.Undo([entry.Id]).Single().State);
        Assert.Empty(Directory.GetFiles(outside));
        Assert.True(File.Exists(entry.Backup));
    }

    /// <summary>Dans un processus à part : la protection ne se retire plus.</summary>
    [Fact]
    public void Le_processus_admin_ne_suit_pas_une_jonction_creee_sans_droits()
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "Une jonction créée avec les droits admin est suivie.");
        var outside = Path.GetDirectoryName(Create(@"dehors\a.txt"))!;
        var link = Path.Combine(_zone, "jonction");
        Junction(link, outside);
        using var child = Process.Start(Path.Combine(AppContext.BaseDirectory, "AxoLot.Harness.exe"), ["jonction", link]);
        Assert.True(child.WaitForExit(30_000));
        Assert.Equal(0, child.ExitCode);
        Assert.Empty(Directory.GetDirectories(outside));
    }

    [Fact]
    public void Fichier_modifie_verrouille_ou_en_double()
    {
        var changed = Create(@"zone\modifie.tmp");
        var locked = Create(@"zone\verrouille.tmp");
        var engine = Sandbox.Engine(_root);
        var plan = engine.Preview([Sandbox.Quarantine(changed), Sandbox.Quarantine(locked), Sandbox.Quarantine(locked.ToUpperInvariant())]);
        File.AppendAllText(changed, "!");
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var results = engine.Execute(plan.Confirm());
            Assert.Equal([ActionState.Abandoned, ActionState.Failed, ActionState.Abandoned], results.Select(r => r.State));
        }
        Assert.True(File.Exists(changed) && File.Exists(locked));
    }

    [Fact]
    public void Sauvegarde_substituee_jamais_restauree()
    {
        var file = Create(@"zone\a.tmp");
        var engine = Sandbox.Engine(_root);
        var entry = Quarantine(engine, file);
        File.Move(entry.Backup!, Path.Combine(_root, "vrai"));
        File.WriteAllText(entry.Backup!, "piège");

        Assert.Equal(ActionState.Verified, engine.Undo([entry.Id]).Single().State);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Deux_fenetres_ne_travaillent_pas_en_meme_temps()
    {
        var file = Create(@"zone\a.tmp");
        var first = Sandbox.Engine(_root);
        var second = Sandbox.Engine(_root);
        first.Checkpoint = _ => Assert.Throws<SafetyException>(() => second.Recover());
        Assert.Equal(ActionState.Verified, Quarantine(first, file).State);
        Assert.Empty(second.Recover());
    }

    [Theory]
    [InlineData("execute", "prepared")]
    [InlineData("execute", "executed")]
    [InlineData("execute", "recorded")]
    [InlineData("undo", "undo-prepared")]
    [InlineData("undo", "undo-executed")]
    [InlineData("purge", "purge-prepared")]
    [InlineData("purge", "purge-executed")]
    public void Arret_brutal_a_chaque_etape_sans_perte(string operation, string step)
    {
        string[] files = [Create(@"zone\1.tmp", "1"), Create(@"zone\2.tmp", "2"), Create(@"zone\sous\3.tmp", "3")];
        using (var child = Process.Start(Path.Combine(AppContext.BaseDirectory, "AxoLot.Harness.exe"), ["crash", _root, operation, step]))
        {
            Assert.True(child.WaitForExit(30_000));
            Assert.NotEqual(2, child.ExitCode); // 2 : étape jamais atteinte
            Assert.NotEqual(0, child.ExitCode);
        }

        var engine = Sandbox.Engine(_root);
        engine.Recover();
        Assert.Empty(engine.Recover());
        var entries = engine.Journal.Recent(100).ToDictionary(e => e.Request.Target);
        Assert.Equal(3, entries.Count);
        Assert.All(entries.Values, e => Assert.Contains(e.State,
            new[] { ActionState.Verified, ActionState.Abandoned, ActionState.Undone, ActionState.Purged }));

        // Chaque fichier est à un seul endroit, celui qu'indique le journal.
        foreach (var (path, entry) in entries)
        {
            Assert.Equal(entry.State is ActionState.Abandoned or ActionState.Undone, File.Exists(path));
            Assert.Equal(entry.State == ActionState.Verified, File.Exists(entry.Backup));
        }
        if (operation != "purge") Assert.DoesNotContain(entries.Values, e => e.State == ActionState.Purged);

        engine.Undo(entries.Values.Select(e => e.Id));
        foreach (var file in files.Where(f => entries[f].State != ActionState.Purged))
            Assert.Equal(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file));
    }

    private static void Junction(string link, string target)
    {
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target]) { RedirectStandardOutput = true })!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }
}
