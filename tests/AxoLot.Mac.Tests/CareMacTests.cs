using System.Diagnostics;
using System.Text;
using AxoLot.Core;
using Xunit;

namespace AxoLot.Mac.Tests;

/// <summary>Maintenance macOS. La quarantaine est essayée par UnixQuarantineTests.</summary>
public sealed class CareMacTests : IDisposable
{
    private readonly string _root = MacFile.Resolve(Directory.CreateTempSubdirectory("axolot-").FullName);

    public CareMacTests() => MacPulse.UseSqlite();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Plist(string label, string more = "") => $"""
        <?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>Label</key><string>{label}</string>
        <key>ProgramArguments</key><array><string>/Applications/Essai & Cie.app/Contents/MacOS/essai</string><string>--fond</string></array>{more}</dict></plist>
        """.Replace("& ", "&amp; ");

    private string Create(string name, string content)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static JournalEntry Run(SafetyEngine engine, ActionRequest request) => engine.Execute(engine.Preview([request]).Confirm())[0];

    [Fact]
    public void Regles_livrees_valides()
    {
        Assert.Equal(13, MacRules.All.Count);
        Assert.All(MacRules.Zones, z => Assert.Contains("/Library/", z));
        foreach (var path in new[] { "%HOME%/Documents", "%CACHE%", "%CACHE%/*/x", "%CACHE%/../x", "/etc/x", "%SUPPORT%/a/*" })
            Assert.Throws<InvalidDataException>(() => MacRules.Parse(new MemoryStream(Encoding.UTF8.GetBytes(
                $$"""[{"id":"a","category":"Mac","paths":["{{path}}"],"exclude":[],"minAgeDays":0,"processes":[],"risk":"Low","selected":true,"source":"https://x","license":"y"}]"""))));
    }

    /// <summary>Le nom d'un programme ouvert doit être celui des règles, espaces compris.</summary>
    [Fact]
    public void Navigateur_ouvert_reconnu()
    {
        const string chrome = "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome";
        Assert.SkipUnless(File.Exists(chrome), "Chrome absent");
        using var process = Process.Start(new ProcessStartInfo(chrome, ["--headless=new", "--remote-debugging-port=0", $"--user-data-dir={_root}/chrome", "about:blank"]) { RedirectStandardError = true })!;
        try
        {
            Thread.Sleep(3000);
            Assert.Equal(["Google Chrome"], MacRules.All.Single(r => r.Id == "chrome").RunningProcesses());
        }
        finally
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            Thread.Sleep(1000);
        }
    }

    [Fact]
    public void Demarrage_desactive_puis_annule()
    {
        var states = new Dictionary<string, string>();
        var agents = new LaunchAgents([_root], arguments =>
        {
            if (arguments[0] == "print-disabled") return "disabled services = {\n" + string.Concat(states.Select(s => $"\t\"{s.Key}\" => {s.Value}\n")) + "}\nlogin item associations = {\n}\n";
            states[arguments[1].Split('/')[2]] = arguments[0] + "d";
            return "";
        });
        var path = Create("a.plist", Plist("essai.un"));
        Process.Start("/usr/bin/plutil", ["-convert", "binary1", path]).WaitForExit();
        Create("b.plist", Plist("essai.deux", "<key>Disabled</key><true/>"));
        Create("c.plist", "illisible");
        Create("d.plist", Plist("essai;rm -rf"));
        Create("e.txt", Plist("essai.trois"));
        var before = File.ReadAllBytes(path);
        var engine = new SafetyEngine(Path.Combine(_root, "data"), [new LaunchAgentHandler(agents)]);

        var programs = agents.Read();
        Assert.Equal([("essai.deux", false), ("essai.un", true)], programs.Select(p => (p.Name, p.Enabled)));
        Assert.Equal(("Essai & Cie", "/Applications/Essai & Cie.app/Contents/MacOS/essai", false), (programs[1].Publisher, programs[1].File, programs[1].FileExists));

        var entries = programs.Select(p => Run(engine, LaunchAgents.Toggle(p, "essai", "https://exemple.test"))).ToList();
        Assert.All(entries, e => Assert.Equal(ActionState.Verified, e.State));
        Assert.Equal([true, false], agents.Read().Select(p => p.Enabled));
        File.Delete(Path.Combine(_root, "b.plist")); // programme désinstallé entre-temps
        Assert.All(engine.Undo(entries.Select(e => e.Id)), e => Assert.Equal(ActionState.Undone, e.State));
        Assert.True(Assert.Single(agents.Read()).Enabled);
        Assert.Equal(before, File.ReadAllBytes(path));

        Assert.All(engine.Preview(new[] { "/System/Library/LaunchAgents/com.apple.Finder.plist", Path.Combine(_root, "../x.plist"), Path.Combine(_root, "d.plist"), Path.Combine(_root, "e.txt") }
            .Select(t => new ActionRequest(ActionKind.SetAutostart, t, "off", "", Risk.Low, ""))).Items, i => Assert.NotNull(i.Refusal));
    }

    [Fact]
    public void Reponse_de_launchctl_illisible_refusee() =>
        Assert.Throws<SafetyException>(() => new LaunchAgents([_root], _ => "autre chose").Read());

    /// <summary>Vrai launchd : laisse un choix enregistré dans le compte, donc seulement sur les Mac jetables de GitHub.</summary>
    [Fact]
    public void Demarrage_avec_le_vrai_launchd()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true", "Mac jetable seulement");
        Create("a.plist", Plist("axolot.essai.launchd"));
        var agents = new LaunchAgents([_root], (Func<string[], string>)typeof(LaunchAgents).GetMethod("Launchctl", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.CreateDelegate(typeof(Func<string[], string>)));
        var engine = new SafetyEngine(Path.Combine(_root, "data"), [new LaunchAgentHandler(agents)]);
        var entry = Run(engine, LaunchAgents.Toggle(Assert.Single(agents.Read()), "essai", "https://exemple.test"));
        Assert.Equal((ActionState.Verified, null), (entry.State, entry.Error));
        Assert.False(Assert.Single(agents.Read()).Enabled);
        Assert.Equal(ActionState.Undone, Assert.Single(engine.Undo([entry.Id])).State);
        Assert.True(Assert.Single(agents.Read()).Enabled);
    }
}
