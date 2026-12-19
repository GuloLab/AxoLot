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
