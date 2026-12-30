using AxoLot.Core;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

public class UpdateTests
{
    /// <summary>Extrait d'une vraie sortie de winget 1.30, coupé n'importe où.</summary>
    [Theory, InlineData(1), InlineData(7), InlineData(1000)]
    public void Avancement_de_winget(int cut)
    {
        const string output = "\x1b]9;4;3;0\x1b\\texte\x1b]9;4;0;0\x1b\\\x1b]9;4;1;1\x1b\\\r  1024 KB / 71.7 MB\x1b]9;4;1;27\x1b\\\x1b]9;4;1;27\x1b\\\x1b]9;4;1;100\x1b\\  71.7 MB\x1b]9;4;3;0\x1b\\";
        var steps = new List<string>();
        var progress = new WingetProgress((phase, percent) => steps.Add($"{phase} {percent}"));
        foreach (var part in output.Chunk(cut)) progress.Add(new(part));
        Assert.Equal(["Downloading 1", "Downloading 27", "Downloading 100", "Installing "], steps);
    }

    [Fact]
    public void La_console_invisible_rend_la_sortie_et_le_code()
    {
        var text = "";
        var code = PseudoConsole.Run(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/d", "/c", "echo", "bonjour&exit", "3"], t => text += t);
        Assert.Equal(3, code);
        Assert.Contains("bonjour", text);
        Assert.Throws<ArgumentException>(() => PseudoConsole.Run("x", ["a b"], _ => { }));
    }

    [Fact]
    public void Materiel_exact_avant_le_nom_general()
    {
        DriverUpdates.Device Device(string hardware, string compatible, string name) => new([hardware], [compatible], new(name, "1.0", new(2025, 1, 1), "oem1.inf"));
        var devices = new[] { Device(@"PCI\VEN_1&DEV_2&REV_3", @"PCI\VEN_1&DEV_4", "un"), Device(@"PCI\VEN_1&DEV_4", @"PCI\VEN_1", "deux") };
        Assert.Equal("deux", DriverUpdates.Match(devices, @"pci\ven_1&dev_4")?.Device);
        Assert.Equal("un", DriverUpdates.Match(devices[..1], @"pci\ven_1&dev_4")?.Device);
        Assert.Null(DriverUpdates.Match(devices, "usb"));
        Assert.True(new DriverUpdate("", "", "", null, new(2024, 1, 1), 0, devices[0].Driver).IsOlder);
        Assert.False(new DriverUpdate("", "", "", null, new(2024, 1, 1), 0, null).IsOlder);
        Assert.True(DriverUpdates.IsFirmware(@"uefi\res_{x}", null) && DriverUpdates.IsFirmware("x", "Firmware"));
    }

    [Fact]
    public void Installation_coupee_jamais_annoncee_reussie()
    {
        Assert.Equal(ActualState.Before, DriverHandler.Inspect([]));
        Assert.Equal(ActualState.Before, DriverHandler.Inspect(["copie", "échec du téléchargement"]));
        Assert.Equal(ActualState.Unknown, DriverHandler.Inspect(["copie", "AxoLot: installation"]));
        Assert.Equal(ActualState.Unknown, DriverHandler.Inspect(["AxoLot: installation", "code 0x1"]));
        Assert.Equal(ActualState.After, DriverHandler.Inspect(["AxoLot: installation", "AxoLot: OK"]));
    }

    [Theory]
    [InlineData(ActualState.Before, ActionState.Failed, nameof(Messages.ResultUnchanged))]
    [InlineData(ActualState.Unknown, ActionState.Conflict, nameof(Messages.ResultUnconfirmed))]
    public void Commande_sans_effet_dite_sans_se_contredire(ActualState actual, ActionState state, string message)
    {
        WindowsSafety.UseWindowsSqlite();
        var engine = new SafetyEngine(Path.Combine(Platforms.Data, Guid.NewGuid().ToString("N")), [new FakeHandler(actual)]);
        var entry = Assert.Single(engine.Execute(engine.Preview([new(ActionKind.UpdateDriver, "a", null, "a", Risk.High, "")]).Confirm()));
        Assert.Equal((state, Messages.ResourceManager.GetString(message)), (entry.State, entry.Error));
    }

    private sealed class FakeHandler(ActualState result = ActualState.After, Steps? steps = null) : IActionHandler
    {
        public ActionKind Kind => ActionKind.UpdateDriver;
        public Reversibility Reversibility => Reversibility.None;
        public Snapshot Capture(ActionRequest request) => request.Target == "absent" ? throw new SafetyException("absent") : new("1", 0);
        public string? Prepare(string id, ActionRequest request) => null;
        public void Execute(JournalEntry entry) => throw new NotSupportedException();
        public void Execute(JournalEntry entry, Action<ActionPhase, int?> report)
        {
            for (var i = 0; i <= 100; i += 50)
            {
                // Un message non lu est sauté, jamais attendu : on le réémet jusqu'à ce que l'interface l'ait lu.
                SpinWait.SpinUntil(() =>
                {
                    report(ActionPhase.Downloading, i);
                    return steps?.Has(entry.Request.Description, i) ?? true;
                }, TimeSpan.FromSeconds(10));
            }
        }
        public void Undo(JournalEntry entry) { }
        public void Purge(JournalEntry entry) { }
        public ActualState Inspect(JournalEntry entry) => result;
    }

    private sealed class Steps : List<ActionProgress>, IProgress<ActionProgress>
    {
        public void Report(ActionProgress value) { lock (this) Add(value); }
        public bool Has(string description, int percent) { lock (this) return Exists(s => s.Description == description && s.Percent == percent); }
    }

    /// <summary>Du processus admin à l'interface : avancement numéroté sans compter les refus, puis la réponse.</summary>
    [Fact]
    public async Task Avancement_transmis_par_le_processus_admin()
    {
        var folder = Directory.CreateTempSubdirectory("axolot").FullName;
        var (pipe, cancel, steps) = (Guid.NewGuid().ToString("N"), TestContext.Current.CancellationToken, new Steps());
        ElevatedAction Action(string target) => new(new(ActionKind.UpdateDriver, target, null, target, Risk.High, ""), "1");
        WindowsSafety.UseWindowsSqlite();
        var server = ElevatedServer.ServeAsync(pipe, Environment.ProcessId, System.Security.Principal.WindowsIdentity.GetCurrent().User!, () => new(folder, [new FakeHandler(steps: steps)]), cancel);
        var reply = await ElevatedClient.ReplyAsync(pipe, Environment.ProcessId, new ExecuteCommand([Action("a"), Action("absent"), Action("b")]), cancel, steps);
        await server.WaitAsync(TimeSpan.FromSeconds(5), cancel);
        Assert.Equal(3, reply.Entries!.Length);
        Assert.All(steps, s => Assert.Equal(2, s.Total));
        Assert.Contains(new(2, 2, "b", ActionPhase.Downloading, 100), steps);
        Directory.Delete(folder, true);
    }

    /// <summary>Une interface figée qui ne lit plus rien ne doit pas retenir une installation.</summary>
    [Fact]
    public void Avancement_non_lu_ne_bloque_pas()
    {
        using var server = new System.IO.Pipes.NamedPipeServerStream(Guid.NewGuid().ToString("N"), System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous, 0, 0);
        var progress = new ProgressSender(server, TestContext.Current.CancellationToken);
        for (var i = 0; i < 1000; i++) progress.Report(new(1, 1, "x", ActionPhase.Installing, i)); // aucun client : l'écriture échoue, sans exception ici
        Assert.True(progress.Completion.IsFaulted);
    }

    [Fact]
    public void Cibles_douteuses_refusees()
    {
        ActionRequest Request(string target, string? argument) => new(ActionKind.UpdateDriver, target, argument, "", Risk.High, "");
        var id = Guid.NewGuid().ToString("D");
        var plan = WindowsSafety.PreviewAdmin([Request("x' or 1=1", "pci"), Request(id, null), Request(id.ToUpperInvariant() + "0", @"UEFI\RES")]);
        Assert.All(plan.Items, i => Assert.NotNull(i.Refusal));
    }
}
