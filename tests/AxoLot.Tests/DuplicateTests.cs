using System.Runtime.InteropServices;
using AxoLot.Core;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Doublons factices dans un dossier de test : jamais dans les fichiers de l'utilisateur.</summary>
public sealed class DuplicateTests : IDisposable
{
    private readonly string _root;
    private readonly string _zone;
    private readonly byte[] _content = new byte[2_000_000];

    public DuplicateTests()
    {
        var root = Path.Combine(Path.GetTempPath(), "AxoLot.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        _root = NativeFile.Resolve(root);
        _zone = Path.Combine(_root, "zone");
        Directory.CreateDirectory(_zone);
        new Random(7).NextBytes(_content);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Create(string relative, byte[] content)
    {
        var path = Path.Combine(_zone, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    private byte[] Changed(int at)
    {
        var copy = (byte[])_content.Clone();
        copy[at] ^= 0xFF;
        return copy;
    }

    private SafetyEngine Engine()
    {
        WindowsSafety.UseWindowsSqlite();
        return new(Path.Combine(_root, "data"), [new QuarantineHandler([_zone], Path.Combine(_root, "data", "quarantine"), kind: ActionKind.QuarantineDuplicate)]);
    }

    private static ActionRequest Remove(string path, string? kept) =>
        new(ActionKind.QuarantineDuplicate, path, kept, "Doublon", Risk.Medium, "Test");

    [DllImport("kernel32", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string link, string existing, nint security);

    [Fact]
    public void Seules_les_vraies_copies_sont_groupees()
    {
        var a = Create(@"a\photo.jpg", _content);
        var b = Create(@"b\photo (1).jpg", _content);
        Create(@"c\fin-differente.jpg", Changed(_content.Length - 1)); // même taille, même début
        Create(@"c\debut-different.jpg", Changed(0));
        Assert.True(CreateHardLink(Path.Combine(_zone, "lien.jpg"), a, 0)); // même fichier sous un autre nom
        Create(@"projet\.git\objet", _content); // dossiers d'outils, ignorés
        Create(@"projet\venv\bin\python", _content);
        Create(@"petit\x.txt", [1, 2, 3]);
        Create(@"petit\y.txt", [1, 2, 3]);

        var groups = Duplicates.Find([_zone, Path.Combine(_zone, "a")], cancel: TestContext.Current.CancellationToken); // dossier inclus deux fois

        var group = Assert.Single(groups);
        Assert.Equal(_content.Length, group.Size);
        Assert.Equal(2, group.Files.Count);
        Assert.Contains(group.Files, f => f.Path == b);
        Assert.Equal(_content.Length, group.Extra);
    }

    /// <summary>Une copie garde la date de modification de l'original : c'est son arrivée qui la trahit.</summary>
    [Fact]
    public void La_plus_ancienne_est_la_premiere_arrivee()
    {
        var written = DateTime.UtcNow.AddDays(-400);
        foreach (var (name, days) in new[] { ("a-copie.jpg", 10), ("b-original.jpg", 400), ("c-copie.jpg", 200) })
        {
            var path = Create(name, _content);
            File.SetCreationTimeUtc(path, DateTime.UtcNow.AddDays(-days));
            File.SetLastWriteTimeUtc(path, written);
        }
        var group = Assert.Single(Duplicates.Find([_zone], cancel: TestContext.Current.CancellationToken));
        Assert.Equal("b-original.jpg", Path.GetFileName(group.Oldest.Path));
    }

    [Theory]
    [InlineData(@"C:\", true)]
    [InlineData(@"C:\Users", true)]
    [InlineData(@"C:\Users\moi", true)]
    [InlineData(@"C:\Users\moi\Documents", false)]
    [InlineData(@"C:\Users\moi2", false)]
    [InlineData(@"D:\", false)]
    public void Un_dossier_qui_contient_le_profil_n_est_pas_personnel(string folder, bool holds) =>
        Assert.Equal(holds, Duplicates.Holds(folder, @"C:\Users\moi"));

    /// <summary>Seuls les gros fichiers des dossiers personnels sont proposés, et le moteur refuse tous les autres.</summary>
    [Fact]
    public void Un_fichier_hors_des_dossiers_personnels_est_refuse()
    {
        var film = Create(@"Documents\film.mkv", _content);
        string[] others =
        [
            Create(@"jeu\niveau.pak", _content), Create(@"Documents\projet\.git\objet.pack", _content), Create(@"Documents\projet\node_modules\outil.exe", _content),
            Create(@"Documents\cache.bin", _content), Create(@"Documents\petit.txt", [1, 2, 3]), Create(@"Documents 2\a.bin", _content),
        ];
        File.SetAttributes(others[3], FileAttributes.Hidden);
        var zone = Path.Combine(_zone, "Documents");

        var report = DiskUsage.Measure(_zone, null, TestContext.Current.CancellationToken, zone);
        Assert.Equal([film], report.Personal.Select(f => f.Path));
        Assert.Equal(7, report.Largest.Count);

        WindowsSafety.UseWindowsSqlite();
        var engine = new SafetyEngine(Path.Combine(_root, "data"), [new QuarantineHandler([zone], Path.Combine(_root, "data", "quarantine"), kind: ActionKind.QuarantineChosen)]);
        var plan = engine.Preview(new[] { film, others[0], others[5], Path.Combine(zone, @"..\jeu\niveau.pak") }.Select(AxoLot.Care.CleaningView.Chosen));
        Assert.Equal([true, false, false, false], plan.Items.Select(i => i.Refusal is null));
        Assert.Equal(1, engine.Execute(plan.Confirm()).Count(e => e.State == ActionState.Verified));
        Assert.Equal((false, 6), (File.Exists(film), others.Count(File.Exists)));
        File.SetAttributes(others[3], FileAttributes.Normal);
    }

    /// <summary>Les vraies zones de ce PC, sans rien lire d'autre.</summary>
    [Fact]
    public void Windows_les_programmes_et_les_reglages_ne_sont_jamais_des_dossiers_personnels()
    {
        foreach (var folder in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.UserProfile })
            Assert.DoesNotContain(Duplicates.Zones, z => QuarantineHandler.InZone(Path.Combine(Environment.GetFolderPath(folder), "a.bin"), z));
    }

    [Fact]
    public void Copie_mise_en_quarantaine_puis_rendue()
    {
        var kept = Create("garde.jpg", _content);
        var extra = Create("copie.jpg", _content);
        var engine = Engine();

        var entry = engine.Execute(engine.Preview([Remove(extra, kept)]).Confirm()).Single();
        Assert.Equal(ActionState.Verified, entry.State);
        Assert.False(File.Exists(extra));
        Assert.True(entry.CanPurge);

        Assert.Equal(ActionState.Undone, engine.Undo([entry.Id]).Single().State);
        Assert.Equal(_content, File.ReadAllBytes(extra));
        Assert.Equal(_content, File.ReadAllBytes(kept));
    }

    [Fact]
    public void Sans_copie_identique_rien_ne_part()
    {
        var a = Create("a.jpg", _content);
        var other = Create("autre.jpg", Changed(1_500_000));
        var engine = Engine();

        Assert.NotNull(engine.Preview([Remove(a, null)]).Items.Single().Refusal);
        Assert.NotNull(engine.Preview([Remove(a, a)]).Items.Single().Refusal);
        Assert.NotNull(engine.Preview([Remove(a, Path.Combine(_root, "hors-zone.jpg"))]).Items.Single().Refusal);

        // Même taille : l'aperçu passe, la comparaison au moment de l'action refuse.
        var entry = engine.Execute(engine.Preview([Remove(a, other)]).Confirm()).Single();
        Assert.NotEqual(ActionState.Verified, entry.State);
        Assert.Equal(_content, File.ReadAllBytes(a));
    }

    [Fact]
    public void Copie_modifiee_apres_l_apercu_sans_changer_de_date_est_reperee()
    {
        var a = Create("a.jpg", _content);
        var b = Create("b.jpg", _content);
        var engine = Engine();
        var plan = engine.Preview([Remove(a, b)]);

        var date = File.GetLastWriteTimeUtc(b);
        File.WriteAllBytes(b, Changed(1_000_000));
        File.SetLastWriteTimeUtc(b, date);

        Assert.NotEqual(ActionState.Verified, engine.Execute(plan.Confirm()).Single().State);
        Assert.True(File.Exists(a));
    }

    [Fact]
    public void Deux_choix_croises_gardent_toujours_une_copie()
    {
        var a = Create("a.jpg", _content);
        var b = Create("b.jpg", _content);
        var engine = Engine();

        var results = engine.Execute(engine.Preview([Remove(a, b), Remove(b, a)]).Confirm());

        Assert.Single(results, r => r.State == ActionState.Verified);
        Assert.True(File.Exists(a) || File.Exists(b));
    }
}
