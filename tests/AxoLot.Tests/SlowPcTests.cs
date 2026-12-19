using System.Diagnostics;
using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Programmes gourmands, recherche d'un écran, corbeille (factice : celle de l'utilisateur n'est jamais touchée).</summary>
public sealed class SlowPcTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("axolot").FullName;
    private BinContent _bin = new(5000, 3);

    public SlowPcTests() => WindowsSafety.UseWindowsSqlite();

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_root, true);
    }

    private SafetyEngine Engine(Action empty) => new(Path.Combine(_root, "donnees"), [new RecycleBinHandler(() => _bin, empty)]);

    private static ActionRequest Empty(string target = RecycleBin.Target) => new(ActionKind.EmptyRecycleBin, target, null, "", Risk.High, "");

    /// <summary>Comparé au temps processeur que Windows attribue à ce même programme.</summary>
    [Fact]
    public async Task A_busy_program_is_measured_like_Windows_does()
    {
        using var me = Process.GetCurrentProcess();
        using var stop = new CancellationTokenSource();
        var burners = Enumerable.Range(0, 2).Select(_ => Task.Factory.StartNew(() => { while (!stop.IsCancellationRequested) { } }, TaskCreationOptions.LongRunning)).ToArray();
        ProgramMeter.Read();
        var (time, processor) = (Stopwatch.GetTimestamp(), me.TotalProcessorTime);
        await Task.Delay(2000, TestContext.Current.CancellationToken);
        var programs = ProgramMeter.Read()!;
        me.Refresh();
        var expected = 100 * (me.TotalProcessorTime - processor) / Stopwatch.GetElapsedTime(time) / Environment.ProcessorCount;
        stop.Cancel();
        await Task.WhenAll(burners);

        var mine = Assert.Single(programs, p => p.Process == me.ProcessName);
        Assert.InRange(mine.Processor, expected * 0.8 - 1, expected * 1.2 + 1);
        Assert.InRange(mine.Memory, 1 << 20, me.WorkingSet64);
        Assert.Contains(programs, p => p.Process == "svchost" && p.Count > 1);
        Assert.DoesNotContain(programs, p => p.Process is "Idle" or "_Total");
    }

    [Fact]
    public void The_verdict_names_what_is_saturated_and_by_whom()
    {
        ProgramLoad[] programs = [new("Jeu", "jeu", 1, 70, 1L << 30, 10), new("Copie", "copie", 1, 12, 5L << 30, 9_000_000)];
        Assert.Equal([Strings.SlowNothing], ProgramsCard.Verdict([programs[0]], 50, null));
        var lines = ProgramsCard.Verdict(programs, 95, 99);
        Assert.Equal(3, lines.Count);
        Assert.Contains("Jeu", lines[0]);
        Assert.All(lines.Skip(1), l => Assert.Contains("Copie", l));
    }

    [Theory]
    [InlineData("lent", "PerformanceTab")]
    [InlineData("MEMOIRE", "PerformanceTab")]
    [InlineData("corbeille", "CleanTab")]
    [InlineData("batterie", "WearTab")]
    [InlineData("mise à jour carte", "SystemDrivers")]
    public void An_everyday_word_finds_its_screen(string text, string key) =>
        Assert.Contains(PageSearch.Find(Pages(), text), p => p.Name == Strings.ResourceManager.GetString(key));

    [Fact]
    public void Every_screen_has_its_words_and_is_found_by_its_name()
    {
        var pages = Pages();
        string[] described = [.. PageSearch.Words.Keys.Select(k => Strings.ResourceManager.GetString(k)!)];
        Assert.All(described, Assert.NotNull);
        Assert.All(pages, p => { Assert.Contains(p.Name, described); Assert.Contains(p.Name, PageSearch.Find(pages, p.Name).Select(f => f.Name)); });
        Assert.Equal(pages.Count, PageSearch.Find(pages, "").Count);
        Assert.Empty(PageSearch.Find(pages, "zzz"));
    }

    private static List<Page> Pages() => [HomeModule.Page, .. CareWindows.Pages, .. HomeModule.Understand, ScheduleSettings.Page, .. PulseModule.Pages, .. PulseModule.Settings()];

    [Fact]
    public void Emptying_the_bin_is_announced_as_final_then_verified()
    {
        var engine = Engine(() => _bin = default);
        var item = engine.Preview([Empty()]).Items[0];
        Assert.Equal((Reversibility.None, 5000L), (item.Reversibility, item.Snapshot!.Size));
        var entry = engine.Execute(engine.Preview([Empty()]).Confirm())[0];
        Assert.Equal(ActionState.Verified, entry.State);
        Assert.Equal(Messages.BinEmpty, engine.Preview([Empty()]).Items[0].Refusal);
    }

    [Fact]
    public void A_bin_changed_since_the_preview_or_another_target_is_refused()
    {
        var emptied = false;
        var engine = Engine(() => emptied = true);
        var plan = engine.Preview([Empty()]).Confirm();
        _bin = new(9000, 4);
        Assert.NotEqual(ActionState.Verified, engine.Execute(plan)[0].State);
        Assert.NotNull(engine.Preview([Empty(@"C:\")]).Items[0].Refusal);
        Assert.False(emptied);
    }
}
