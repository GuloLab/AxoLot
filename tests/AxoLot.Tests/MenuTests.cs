using System.Text.Json;
using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Menus plus courts, accords, noms lisibles et sessions.</summary>
public sealed class MenuTests
{
    [Fact]
    public void AxoLot_has_37_screens_and_every_former_name_still_finds_one()
    {
        Page[] pages = [HomeModule.Page, .. CareWindows.Pages(), .. HomeModule.Understand, .. PulseModule.Pages, .. PulseModule.Settings()];
        Assert.Equal(37, pages.Length);
        (string Former, string Now)[] moved = [("gros fichiers", Strings.DiskTab), ("place libre", Strings.DiskTab), ("espace par programme", Strings.ProgramsTab), ("antivirus", Strings.SecurityTab),
            ("entretien du disque", Strings.RepairTab), ("réseau", Strings.RepairTab), ("analyse planifiée", Strings.SettingsTab), ("téléchargements", Strings.CleanTab), ("purger", Strings.QuarTab), ("winsxs", Strings.WinSpaceTab), ("bruit", Strings.AuditTab), ("turbo", Strings.PowerTab), ("autonomie", Strings.PowerTab)];
        Assert.Equal(Strings.PerformanceTab, PageSearch.Find(pages, "session").First().Name);
        Assert.All(moved, m => Assert.Contains(m.Now, PageSearch.Find(pages, m.Former).Select(p => p.Name)));
    }

    /// <summary>Place hors barre des tâches : grand écran, portable en 1366 × 768, écran 1024 × 768, Full HD agrandi à 200 %.</summary>
    [Theory]
    [InlineData(1920, 1032, 1240, 820)]
    [InlineData(1366, 720, 1240, 672)]
    [InlineData(1024, 720, 1008, 672)]
    [InlineData(960, 492, 944, 444)]
    public void The_window_opens_no_larger_than_the_screen(double width, double height, double expectedWidth, double expectedHeight) =>
        Assert.Equal(new Avalonia.Size(expectedWidth, expectedHeight), AxoApp.Fit(new(width, height)));

    [Theory]
    [InlineData("{0} dossier(s) vide(s)", 1, "1 dossier vide")]
    [InlineData("{0} dossier(s) vide(s)", 0, "0 dossier vide")]
    [InlineData("{0} dossier(s) vide(s)", 2, "2 dossiers vides")]
    [InlineData("Remove {0} entry(ies)", 1, "Remove 1 entry")]
    [InlineData("Remove {0} entry(ies)", 5, "Remove 5 entries")]
    [InlineData("launchctl(1), {0} copie(s)", 3, "launchctl(1), 3 copies")]
    [InlineData("élément(s) : {0}", 1, "élément(s) : 1")]
    public void A_word_agrees_with_the_number_before_it(string format, int number, string expected) => Assert.Equal(expected, Plural.Format(format, number));

    [Fact]
    public void Each_word_follows_its_own_number() => Assert.Equal("2 actions réussies, 1 non effectuée.", Plural.Format("{0} action(s) réussie(s), {1} non effectuée(s).", 2, 1));

    [Fact]
    public void A_program_is_named_by_its_file_but_a_Windows_tool_is_not()
    {
        Assert.Null(ProgramTitle.Of(Path.Combine(Environment.SystemDirectory, "rundll32.exe")));
        Assert.Null(ProgramTitle.Of(null));
        Assert.Null(ProgramTitle.Of(@"C:\absent\absent.exe"));
        Assert.Equal("Microsoft Edge", new StartupProgram("MicrosoftEdgeAutoLaunch_0D25", "", null, true, null, SignatureState.Valid, true, false, "", "Microsoft Edge").Label);
    }

    [Fact]
    public void A_session_keeps_the_extremes_and_survives_the_settings_file()
    {
        var start = DateTimeOffset.Now;
        var sensor = new SensorState(new("/cpu/0/temperature/0", "Processeur", HardwareKind.Cpu, "CPU Package", SensorUnit.Temperature, null));
        var recorder = new SessionRecorder(start);
        foreach (var value in new float?[] { 50, 90, null, 70 })
        {
            sensor.Add(start, sensor.Reading with { Value = value });
            recorder.Add([sensor]);
        }
        var value1 = Assert.Single(recorder.Stop(start.AddMinutes(3)).Values);
        Assert.Equal((50f, 70f, 90f), (value1.Min, value1.Average, value1.Max));

        var root = Directory.CreateTempSubdirectory("axolot").FullName;
        try
        {
            var path = Path.Combine(root, "pulse.json");
            PulseSettings.Update(path, s => s.Sessions.Add(recorder.Stop(start.AddMinutes(3))));
            Assert.Equal(value1, Assert.Single(PulseSettings.Load(path).Sessions).Values[0]);
            Assert.Contains("\"Temperature\"", File.ReadAllText(path));
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>Retour à une version antérieure : la 1.8.2 plantait à l'ouverture sur une action ajoutée après elle.</summary>
    [Fact]
    public void An_action_from_a_newer_version_is_shown_but_never_undone()
    {
        var root = Directory.CreateTempSubdirectory("axolot").FullName;
        try
        {
            var engine = new SafetyEngine(root, []);
            var entry = new JournalEntry("1", "s", DateTimeOffset.Now, new(ActionKind.QuarantineFile, "cible", null, "Action future", Risk.Low, "Test"), Reversibility.Full, "", null, 0, ActionState.Verified, null);
            engine.Journal.Add([entry, entry with { Id = "2", State = ActionState.Prepared }]);
            using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(root, "journal.db")};Pooling=False"))
            {
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = "UPDATE actions SET kind='ActionDeDemain'";
                cmd.ExecuteNonQuery();
            }
            Assert.Empty(engine.Recover());
            var read = engine.Journal.Find("1")!;
            Assert.Equal("Action future", read.Request.Description);
            Assert.False(read.CanUndo || read.CanPurge);
            Assert.Equal(0, Assert.Single(engine.Journal.Sessions(5)).Undoable);
            Assert.Empty(engine.Undo(["1"]));
        }
        finally { Directory.Delete(root, true); }
    }
}
