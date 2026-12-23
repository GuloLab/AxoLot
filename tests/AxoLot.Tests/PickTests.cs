using AxoLot.Care;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Cases à trois états, quarantaine partielle et bilan.</summary>
public sealed class PickTests
{
    private static PickItem Item(string path, long size, int daysOld = 0) => new(path, path, size, DateTime.Today.AddDays(-daysOld), [path]);

    [Fact]
    public void A_group_is_checked_unchecked_or_partly_checked()
    {
        var (a, b) = (Item("a.tmp", 1), Item("b.tmp", 2));
        var group = new PickGroup("Cache", "", "", [a, b]);
        Assert.False(PickList.State([(group, [a, b])]));
        group.Select([a], true);
        Assert.Null(PickList.State([(group, [a, b])]));
        group.Select([b], true);
        Assert.True(PickList.State([(group, [a, b])]));
    }

    [Fact]
    public void A_blocked_group_can_not_be_checked_and_does_not_hold_back_the_others()
    {
        var (open, closed) = (new PickGroup("Ouvert", "", "", [Item("a", 1)]) { Blocked = "Ferme-le" }, new PickGroup("Fermé", "", "", [Item("b", 1)]));
        foreach (var group in new[] { open, closed }) group.Select(group.Items, true);
        Assert.Empty(open.Selected);
        Assert.True(PickList.State([(open, [.. open.Items]), (closed, [.. closed.Items])]));
        Assert.False(PickList.State([(open, [.. open.Items])]));
    }

    [Fact]
    public void Searching_and_sorting_change_what_is_shown_not_what_is_checked()
    {
        var group = new PickGroup("Téléchargements", "", "", [Item(@"c:\jeu.iso", 5, 10), Item(@"c:\photo.zip", 9, 90), Item(@"c:\vieux.iso", 1, 300)]);
        group.Select(group.Items, true);
        Assert.Equal([9L, 5L, 1L], PickList.Visible(group, null, 0).Select(i => i.Size));
        Assert.Equal([1L, 9L, 5L], PickList.Visible(group, "", 1).Select(i => i.Size));
        var shown = PickList.Visible(group, ".ISO", 2);
        Assert.Equal([5L, 1L], shown.Select(i => i.Size));
        Assert.Equal(3, PickList.Visible(group, "téléch", 0).Count); // le nom de la source montre tout
        group.Select(shown, false); // décocher pendant une recherche ne touche que ce qui est montré
        Assert.Equal(9, Assert.Single(group.Chosen).Size);
    }

    /// <summary>Du vrai moteur jusqu'à l'écran : une partie remise, une partie purgée, le reste toujours en quarantaine.</summary>
    [Fact]
    public void Part_of_the_quarantine_is_put_back_and_part_is_deleted()
    {
        var root = NativeFile.Resolve(Directory.CreateTempSubdirectory("axolot").FullName);
        try
        {
            var zone = Sandbox.Zone(root);
            Directory.CreateDirectory(zone);
            string[] files = [.. Enumerable.Range(0, 6).Select(i => Path.Combine(zone, i + ".tmp"))];
            foreach (var file in files) File.WriteAllText(file, Path.GetFileName(file));
            var engine = Sandbox.Engine(root);
            var done = engine.Execute(engine.Preview(files.Select(Sandbox.Quarantine)).Confirm());

            var sections = QuarantineView.Sections(done.Select(e => (e, false)), DateTimeOffset.Now);
            Assert.Empty(sections[0].Groups);
            var group = Assert.Single(sections[1].Groups);
            Assert.Equal((6, 0), (group.Items.Count, group.Selected.Count)); // rien n'est coché d'office
            Assert.Single(QuarantineView.Sections(done.Select(e => (e, false)), DateTimeOffset.Now.AddDays(8))[0].Groups);

            group.Select(group.Items.Take(2), true);
            Assert.All(engine.Undo(group.Chosen.SelectMany(i => i.Targets)), e => Assert.Equal(ActionState.Undone, e.State));
            group.Selected.Clear();
            group.Select(group.Items.Skip(2).Take(3), true);
            Assert.All(engine.Purge(group.Chosen.SelectMany(i => i.Targets)), e => Assert.Equal(ActionState.Purged, e.State));

            Assert.Equal(files[..2], Directory.GetFiles(zone).Order());
            Assert.Equal("0.tmp", File.ReadAllText(files[0]));
            Assert.Equal(files[5], Assert.Single(engine.Journal.WithStates(ActionState.Verified)).Request.Target);
            Assert.Single(Directory.GetFiles(Path.Combine(root, "data", "quarantine")));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void The_report_separates_freed_kept_and_left_with_the_reasons()
    {
        static JournalEntry Entry(string path, long size, ActionState state, string? error = null) =>
            new(path, "s", DateTimeOffset.Now, new(ActionKind.QuarantineFile, path, null, "x", Risk.Low, "y"), Reversibility.Full, "", null, size, state, error);
        var report = CleaningView.Report([Entry("a", 2048, ActionState.Purged)], [Entry("b", 1024, ActionState.Verified)],
            [Entry(@"c:\x\1", 1, ActionState.Failed, @"Utilisé par un autre programme : c:\x\1"), Entry(@"c:\x\2", 1, ActionState.Failed, @"Utilisé par un autre programme : c:\x\2")]).Split('\n');
        Assert.Equal(4, report.Length);
        Assert.StartsWith("2 Ko libérés, 1 fichier supprimé", report[0]);
        Assert.Contains("1 Ko", report[1]);
        Assert.Equal("Laissé en place : 2 éléments.", report[2]);
        Assert.Equal("• 2 × Utilisé par un autre programme", report[3]);
    }
}
