using System.Text;
using AxoLot.Core;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Paquets de développement, avec les vraies règles sur un faux profil. Un paquet part, revient ou reste entier.</summary>
public sealed class PackageTests : IDisposable
{
    private readonly string _profile = NativeFile.Resolve(Directory.CreateTempSubdirectory("axolot-paquets").FullName);
    private readonly SafetyEngine _engine;

    public PackageTests() => _engine = Sandbox.PackageEngine(_profile);

    public void Dispose()
    {
        FolderQuarantineHandler.Delete(_profile);
    }

    private string Create(string relative, string content = "contenu")
    {
        var path = Path.Combine(_profile, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private string Package(string name)
    {
        foreach (var file in new[] { @"lib\net10.0\a.dll", @"lib\net10.0\b.dll", ".nupkg.metadata" }) Create($@".nuget\packages\{name}\{file}", name + file);
        return Path.Combine(_profile, @".nuget\packages", name);
    }

    private JournalEntry Remove(string folder) => _engine.Execute(_engine.Preview([Sandbox.Package(folder)]).Confirm()).Single();

    private string[] Tree() => [.. CleaningScanner.Files(_profile).Where(f => !f.Path.StartsWith(Path.Combine(_profile, "data"), StringComparison.Ordinal))
        .Select(f => $"{f.Path}|{File.ReadAllText(f.Path)}|{File.GetLastWriteTimeUtc(f.Path):O}|{File.GetAttributes(f.Path)}").Order()];

    [Fact]
    public void Only_complete_packages_and_caches_are_offered()
    {
        string[] packages = [Package(@"alpha\1.0.0"), Package(@"alpha\2.0.0-rc.1"), Package(@"beta\1.0.0")];
        Create(@".nuget\packages\gamma\1.0.0\lib\a.dll"); // en cours d'extraction : NuGet n'a pas fini
        Create(@".nuget\packages\.tools\outil\1.0.0\net10.0\project.assets.json");
        Create(@".nuget\NuGet\NuGet.Config");
        Assert.Equal(packages, Sandbox.Packages(_profile, "nuget-packages").Select(r => r.Target).Order());

        string[] caches = [@".cargo\git\checkouts", @".cargo\git\db", @".cargo\registry\cache", @".cargo\registry\src"];
        foreach (var cache in caches) Create(cache + @"\source\x\fichier");
        foreach (var kept in new[] { @"bin\outil.exe", "config.toml", "credentials.toml", ".crates.toml", ".crates2.json", @"registry\index\x\a" }) Create(@".cargo\" + kept);
        Assert.Equal(caches.Select(c => Path.Combine(_profile, c)), Sandbox.Packages(_profile, "cargo").Select(r => r.Target).Order());
    }

    [Theory]
    [InlineData(@".nuget\packages")]
    [InlineData(@".nuget\packages\alpha")]
    [InlineData(@".nuget\packages\alpha\1.0.0\lib")]
    [InlineData(@".nuget\packages\gamma\1.0.0")] // sans marqueur
    [InlineData(@".cargo")]
    [InlineData(@".cargo\bin")]
    [InlineData(@".cargo\registry")]
    public void Any_other_folder_is_refused(string folder)
    {
        Package(@"alpha\1.0.0");
        Create(@".nuget\packages\gamma\1.0.0\lib\a.dll");
        Create(@".cargo\bin\outil.exe");
        Create(@".cargo\registry\cache\x\a.crate");
        var before = Tree();
        Assert.NotNull(_engine.Preview([Sandbox.Package(Path.Combine(_profile, folder))]).Items.Single().Refusal);
        Assert.Equal(before, Tree());
    }

    [Fact]
    public void A_package_leaves_whole_and_comes_back_identical()
    {
        var package = Package(@"alpha\1.0.0");
        File.SetAttributes(Path.Combine(package, @"lib\net10.0\a.dll"), FileAttributes.ReadOnly | FileAttributes.Hidden);
        var before = Tree();

        var entry = Remove(package);
        Assert.Equal((ActionState.Verified, false, true, true), (entry.State, Directory.Exists(package), entry.CanUndo, entry.CanPurge));
        Directory.Delete(Path.GetDirectoryName(package)!); // recréé au retour
        Assert.Equal(ActionState.Undone, _engine.Undo([entry.Id]).Single().State);
        Assert.Equal(before, Tree());
    }

    [Fact]
    public void A_package_in_use_or_changed_since_the_preview_stays_whole()
    {
        var package = Package(@"alpha\1.0.0");
        var before = Tree();
        // Ouvert en partageant tout : le fichier seul pourrait être déplacé, pas le dossier.
        using (new FileStream(Path.Combine(package, @"lib\net10.0\b.dll"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            var entry = Remove(package);
            Assert.Equal((ActionState.Failed, string.Format(Messages.PathInUse, package)), (entry.State, entry.Error));
        }
        Assert.Equal(before, Tree());

        var plan = _engine.Preview([Sandbox.Package(package)]);
        Create(@".nuget\packages\alpha\1.0.0\lib\net10.0\c.dll");
        Assert.Equal(ActionState.Abandoned, _engine.Execute(plan.Confirm()).Single().State);
        Assert.Equal(before.Length + 1, Tree().Length);
    }

    [Fact]
    public void A_package_downloaded_again_is_never_overwritten()
    {
        var package = Package(@"alpha\1.0.0");
        var entry = Remove(package);
        Create(@".nuget\packages\alpha\1.0.0\.nupkg.metadata", "nouveau");
        var before = Tree();
        Assert.Equal(ActionState.Verified, _engine.Undo([entry.Id]).Single().State);
        Assert.Equal(before, Tree());
        Assert.Equal(ActionState.Purged, _engine.Purge([entry.Id]).Single().State);
        Assert.Equal(before, Tree());
    }

    [Fact]
    public void An_interrupted_purge_can_only_be_finished()
    {
        var package = Package(@"alpha\1.0.0");
        File.SetAttributes(Path.Combine(package, @"lib\net10.0\a.dll"), FileAttributes.ReadOnly);
        var entry = Remove(package);
        using (File.Open(Path.Combine(entry.Backup!, @"lib\net10.0\b.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Equal(ActionState.Verified, _engine.Purge([entry.Id]).Single().State); // rien n'est commencé
        Assert.True(Directory.Exists(entry.Backup));

        Directory.Move(entry.Backup!, entry.Backup + "-purge");
        File.Delete(Path.Combine(entry.Backup + "-purge", ".nupkg.metadata")); // coupure au milieu
        Assert.Equal((ActionState.Verified, Messages.UpdateCachePurged), (_engine.Undo([entry.Id]).Single() is var undo ? undo.State : default, undo.Error));
        Assert.False(Directory.Exists(package));
        Assert.Equal(ActionState.Purged, _engine.Purge([entry.Id]).Single().State);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_profile, @"data\quarantine")));
    }

    [Theory]
    [InlineData("\"risk\":\"Medium\"", "\"risk\":\"Low\"")]
    [InlineData("\"selected\":false", "\"selected\":true")]
    [InlineData("\"minAgeDays\":0", "\"minAgeDays\":7")]
    [InlineData("\"exclude\":[]", "\"exclude\":[\"a\"]")]
    [InlineData("\"whole\":true,", "")]
    [InlineData(",\"marker\":\".x\"", "")]
    public void A_rule_can_not_offer_folders_as_safe_checked_or_without_a_marker(string from, string to)
    {
        const string Json = """[{"id":"a","category":"Dev","paths":["%NUGET%\\packages\\*\\*"],"exclude":[],"minAgeDays":0,"processes":[],"risk":"Medium","selected":false,"source":"https://x","license":"y","whole":true,"marker":".x"}]""";
        static CleaningRule[] Parse(string json) => CleaningRules.Parse(new MemoryStream(Encoding.UTF8.GetBytes(json)));
        Assert.Single(Parse(Json));
        Assert.Contains(from, Json);
        Assert.Throws<InvalidDataException>(() => Parse(Json.Replace(from, to)));
    }

    [Fact]
    public void Files_of_a_package_can_not_leave_one_by_one()
    {
        Assert.Equal(["cargo", "nuget-packages"], CleaningRules.All.Where(r => r.Whole).Select(r => r.Id).Order());
        Assert.DoesNotContain(CleaningRules.Zones, z => z.Contains(@"\.nuget", StringComparison.Ordinal) || z.Contains(@"\.cargo", StringComparison.Ordinal));
    }
}
