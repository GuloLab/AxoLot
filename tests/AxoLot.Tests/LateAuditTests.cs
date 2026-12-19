using System.Net;
using AxoLot.Core;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Derniers points de l'audit : raccourcis, TRIM, nouvelle version. Raccourcis factices, faits par Windows.</summary>
public sealed class LateAuditTests : IDisposable
{
    private readonly string _root = NativeFile.Resolve(Directory.CreateTempSubdirectory("axolot").FullName);

    public LateAuditTests() => WindowsSafety.UseWindowsSqlite();

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_root, true);
    }

    private string In(string path)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return full;
    }

    private string Link(string name, string target)
    {
        var path = In(@"bureau\" + name + ".lnk");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        var link = shell.CreateShortcut(path);
        link.TargetPath = target;
        link.Arguments = "-x";
        link.Description = "é";
        link.Save();
        return path;
    }

    [Fact]
    public void Only_a_shortcut_whose_target_is_surely_gone_is_offered()
    {
        string here = In("ici.exe"), gone = In("parti é.exe"), moved = In("deplace.exe");
        foreach (var file in new[] { here, gone, moved }) File.WriteAllText(file, "");
        Link("ici", here);
        var broken = Link("casse", gone);
        Link("deplace", moved);
        Link("absent", @"Q:\absent\app.exe");
        Link("windows", Path.Combine(Environment.SystemDirectory, "axolot-absent.exe"));
        File.WriteAllBytes(In(@"bureau\abime.lnk"), [0x4C, 0, 0, 0, 1, 2, 3]);
        File.Copy(broken, In(@"bureau\texte.txt"));
        File.Delete(gone);
        File.Move(moved, In(@"ailleurs\autre-nom.exe"));

        var found = Assert.Single(Shortcuts.Find([In(@"bureau\x")[..^2]], admin: false));
        Assert.Equal((broken, gone), (found.Path, found.File));
        // Une copie coupée n'importe où ne fait ni planter ni proposer autre chose.
        var bytes = File.ReadAllBytes(broken);
        for (var length = 0; length < bytes.Length; length += 7)
        {
            File.WriteAllBytes(In(@"coupe\c.lnk"), bytes[..length]);
            Assert.True(Shortcuts.Missing(In(@"coupe\c.lnk")) is null || Shortcuts.Missing(In(@"coupe\c.lnk")) == gone);
        }
    }

    [Fact]
    public void A_broken_shortcut_is_quarantined_then_restored_but_never_a_working_one()
    {
        string gone = In("parti.exe"), returns = In("revient.exe");
        foreach (var file in new[] { gone, returns }) File.WriteAllText(file, "");
        string broken = Link("casse", gone), back = Link("revenu", returns), text = In(@"bureau\note.txt"), outside = In("dehors.lnk");
        File.Delete(gone);
        File.Delete(returns);
        File.WriteAllText(text, "");
        File.Copy(broken, outside);
        var before = File.ReadAllBytes(broken);
        var engine = new SafetyEngine(In(@"donnees\x")[..^2], [WindowsSafety.ShortcutHandler([In(@"bureau\x")[..^2]], In(@"donnees\x")[..^2])]);
        var plan = engine.Preview(new[] { broken, back, text, outside }.Select(p => new ActionRequest(ActionKind.QuarantineShortcut, p, null, "", Risk.Low, "")));
        Assert.Equal([false, false, true, true], plan.Items.Select(i => i.Refusal is not null));

        File.WriteAllText(returns, ""); // la cible revient entre l'aperçu et l'accord
        var results = engine.Execute(plan.Confirm());
        Assert.Equal((ActionState.Verified, true, true), (results[0].State, results[0].CanUndo, results[0].CanPurge));
        Assert.NotEqual(ActionState.Verified, results[1].State);
        Assert.True(!File.Exists(broken) && File.Exists(back) && File.Exists(outside));
        Assert.Equal(ActionState.Undone, engine.Undo([results[0].Id])[0].State);
        Assert.Equal(before, File.ReadAllBytes(broken));
    }

    [Fact]
    public void A_shortcut_of_every_account_is_known_to_the_preview_made_without_rights()
    {
        var plan = WindowsSafety.PreviewAdmin(new[] { Path.Combine(Shortcuts.AdminZones[0], "axolot-absent.lnk"), In("dehors.lnk") }
            .Select(p => new ActionRequest(ActionKind.QuarantineShortcut, p, null, "", Risk.Low, "")));
        Assert.All(plan.Items, i => Assert.True(i.Refusal is not null && i.Refusal != Messages.ActionForbidden, i.Refusal));
        Assert.NotEqual(plan.Items[0].Refusal, plan.Items[1].Refusal); // seul le second est refusé pour son dossier
    }

    [Theory]
    [InlineData("windows", "1.9.0", "1.10.0")]
    [InlineData("windows", "1.10.0", null)]
    [InlineData("windows", "2.0.0", null)]
    [InlineData("linux", "2.0.0-beta.3", "2.0.0-beta.10")]
    [InlineData("linux", "2.0.0-alpha.11", "2.0.0-beta.10")]
    [InlineData("linux", "2.0.0", null)]
    [InlineData("macos", "3.0.0-alpha.5", null)]
    public void The_newest_published_version_of_this_system_is_found(string system, string current, string? expected)
    {
        const string json = """
            [{"tag_name":"windows-1.9.0"},{"tag_name":"windows-1.10.0"},{"tag_name":"linux-2.0.0-beta.4"},{"tag_name":"linux-2.0.0-beta.10"},{"tag_name":"macos-3.0.0-alpha.5"},
             {"tag_name":"windows-9.0.0/../../autre"},{"tag_name":"windows-9.9"},{"tag_name":"9.0.0"},{"tag_name":null}]
            """;
        Assert.Equal(expected, Releases.Newer(json, system, current));
    }

    private sealed class Fake(HttpStatusCode code, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Seen { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Seen = request;
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) });
        }
    }

    [Fact]
    public async Task The_request_says_nothing_about_this_PC_and_a_refusal_is_explained()
    {
        var fake = new Fake(HttpStatusCode.OK, """[{"tag_name":"windows-99.0.0"}]""");
        Assert.Equal("99.0.0", await Releases.NewerAsync("1.9.0", fake));
        Assert.Equal(("https://api.github.com/repos/GuloLab/AxoLot/releases?per_page=100", "AxoLot"), (fake.Seen!.RequestUri!.ToString(), fake.Seen.Headers.UserAgent.ToString()));
        Assert.Single(fake.Seen.Headers);
        foreach (var (code, body) in new[] { (HttpStatusCode.NotFound, "{}"), (HttpStatusCode.OK, "<html>"), (HttpStatusCode.OK, "{}"), (HttpStatusCode.OK, "[{}]") })
            await Assert.ThrowsAsync<SafetyException>(() => Releases.NewerAsync("1.9.0", new Fake(code, body)));
    }

    [Fact]
    public void Maintenance_dates_are_read_by_drive_whatever_the_language()
    {
        static LogEntry Entry(int day, string what, string volume) => new("Microsoft-Windows-Defrag", 258, 0, new(2026, 12, day, 0, 0, 0, TimeSpan.Zero), day, "Application", [("", what), ("", volume)], []);
        var dates = EventCollector.Optimizations([Entry(1, "réoptimisation", "OS (C:)"), Entry(8, "retrim", "OS (C:)"), Entry(3, "retrim", "(D:)"), Entry(9, "retrim", @"\\?\Volume{1}")]);
        Assert.Equal(["C:", "D:"], dates.Keys.Order());
        Assert.Equal((8, 3), (dates["C:"].Day, dates["D:"].Day));
    }

    [Theory]
    [InlineData("Trim")]
    [InlineData("Trim C")]
    [InlineData("Trim C: /X")]
    [InlineData("Trim Q:")]
    public void Trim_accepts_one_internal_drive_and_nothing_else(string target) => Assert.Throws<SafetyException>(() => ToolHandler.Parse(target));
}
