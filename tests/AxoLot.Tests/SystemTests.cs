using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using AxoLot.Core;
using AxoLot.Windows;
using Microsoft.Win32;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Registre dans une clé dédiée, services en lecture seule, protocole admin sans élévation.</summary>
public sealed class SystemTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "AxoLot.Tests", Guid.NewGuid().ToString("N"));
    private readonly string _key = @"Software\AxoLot.Tests-" + Guid.NewGuid().ToString("N");

    public SystemTests() => WindowsSafety.UseWindowsSqlite();

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private SafetyEngine Engine() => new(_root, [new RegistryHandler($@"HKCU\{_key}"), new ServiceHandler()]);

    private ActionRequest Set(string name, RegistryData? data) => new(ActionKind.SetRegistryValue, $@"HKCU\{_key}|{name}",
        data is null ? null : JsonSerializer.Serialize(data), "Essai", Risk.Low, "Test");

    private static JournalEntry Execute(SafetyEngine engine, ActionRequest request) =>
        engine.Execute(engine.Preview([request]).Confirm()).Single();

    [Fact]
    public void Le_processus_admin_refuse_un_nombre_a_la_place_d_un_nom()
    {
        var enums = typeof(ProtocolJson).GetProperties().Select(p => p.PropertyType).Where(p => p.IsGenericType).Select(p => p.GenericTypeArguments[0]).Where(t => t.IsEnum).ToList();
        Assert.Contains(typeof(ActionKind), enums);
        var options = ElevatedProtocol.Info<ElevatedCommand>().Options;
        Assert.All(enums, e => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("0", options.GetTypeInfo(e))));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("""{"op":"undo","Ids":["a"],"Autre":1}""", ElevatedProtocol.Info<ElevatedCommand>()));
        Assert.ThrowsAny<Exception>(() => JsonSerializer.Deserialize("""{"op":"autre"}""", ElevatedProtocol.Info<ElevatedCommand>()));
        Assert.IsType<UndoCommand>(JsonSerializer.Deserialize("""{"op":"undo","Ids":["a"]}""", ElevatedProtocol.Info<ElevatedCommand>()));
    }

    [Fact]
    public void Le_journal_des_versions_precedentes_reste_lisible()
    {
        // L'annulation compare des textes écrits par une version plus ancienne : la forme ne doit pas changer d'un caractère.
        var data = new RegistryData(RegistryValueKind.String, ["é < \"x\" + \\"]);
        Assert.Equal(JsonSerializer.Serialize(data), data.ToJson());
        var state = new RegistryHandler.State(true, data);
        Assert.Equal(JsonSerializer.Serialize(state), JsonSerializer.Serialize(state, WindowsJson.Default.State));
        var node = new RegistryEntryHandler.Node(new() { ["é"] = data }, new() { ["sous"] = new([], []) });
        Assert.Equal(JsonSerializer.Serialize(node), JsonSerializer.Serialize(node, WindowsJson.Default.Node));
        var e = new PcEvent(DateTimeOffset.Now, EventKind.Driver, "clé", "titre", "détail", "preuve");
        Assert.Equal(JsonSerializer.Serialize(e), JsonSerializer.Serialize(e, EventJson.Default.PcEvent));
    }

    [Fact]
    public void Un_composant_de_Windows_s_appelle_par_son_nom()
    {
        using (var list = ComObject.Create("Scripting.Dictionary"))
        {
            list.Call("Add", "un", 1);
            list.Call("Add", "deux", null);
            Assert.Equal(2, list["Count"]);
            Assert.Equal(1, list.Call("Item", "un"));
            Assert.Null(list.Call("Item", "deux"));
            Assert.Throws<System.Runtime.InteropServices.COMException>(() => list["Inconnu"]);
            Assert.Throws<System.Runtime.InteropServices.COMException>(() => list.Call("Add", "un", 2)); // déjà présent
            list.Dispose();
            Assert.Throws<ObjectDisposedException>(() => list["Count"]);
        }
        Assert.Throws<System.Runtime.InteropServices.COMException>(() => ComObject.Create("AxoLot.Inconnu"));
        Assert.Throws<FileNotFoundException>(() => ScheduledTasks.With(s => s.Child("GetFolder", @"\").Child("GetTask", "AxoLot inconnu")));
        using var wmi = ComObject.Wmi();
        Assert.Equal(Environment.MachineName, wmi.Query("SELECT Name FROM Win32_ComputerSystem").Single()["Name"]);
        Assert.Throws<SafetyException>(() => Inventory.Query("SELECT Name FROM AxoLot_Inconnu", o => o["Name"]));
    }

    [Fact]
    public void Registre_restaure_chaque_type_a_l_identique()
    {
        (RegistryValueKind Kind, object Value)[] originals =
        [
            (RegistryValueKind.String, "é"), (RegistryValueKind.ExpandString, "%TEMP%\\x"), (RegistryValueKind.DWord, -1),
            (RegistryValueKind.QWord, long.MaxValue), (RegistryValueKind.Binary, new byte[] { 0, 255 }),
            (RegistryValueKind.MultiString, new[] { "a", "b" }),
        ];
        using var key = Registry.CurrentUser.CreateSubKey(_key);
        var engine = Engine();
        foreach (var (kind, value) in originals)
        {
            key.SetValue(kind.ToString(), value, kind);
            var entry = Execute(engine, Set(kind.ToString(), kind == RegistryValueKind.DWord ? null : new(RegistryValueKind.DWord, ["7"])));
            Assert.Equal(ActionState.Verified, entry.State);
            Assert.Equal(ActionState.Undone, engine.Undo([entry.Id]).Single().State);
            Assert.Equal(kind, key.GetValueKind(kind.ToString()));
            Assert.Equal(value, key.GetValue(kind.ToString(), null, RegistryValueOptions.DoNotExpandEnvironmentNames));
        }
    }

    [Fact]
    public void Registre_retire_la_cle_creee_et_respecte_un_changement_ulterieur()
    {
        var engine = Engine();
        var created = Execute(engine, Set("v", new(RegistryValueKind.DWord, ["1"])));
        Assert.Equal(ActionState.Undone, engine.Undo([created.Id]).Single().State);
        Assert.Null(Registry.CurrentUser.OpenSubKey(_key));

        var entry = Execute(engine, Set("v", new(RegistryValueKind.DWord, ["1"])));
        using var key = Registry.CurrentUser.OpenSubKey(_key, writable: true)!;
        key.SetValue("v", 2);
        Assert.NotNull(engine.Undo([entry.Id]).Single().Error);
        Assert.Equal(2, key.GetValue("v"));
    }

    [Fact]
    public void Registre_refuse_les_autres_cles_et_les_valeurs_invalides()
    {
        var engine = Engine();
        ActionRequest[] bad =
        [
            Set("v", null) with { Target = @"HKLM\Software\Microsoft\Windows\CurrentVersion\Run|x" },
            Set("v", null) with { Target = $@"HKCU\{_key}\sous|x" },
            Set("v", null) with { Target = $@"HKCU\{_key}" },
            Set("v", new(RegistryValueKind.DWord, ["texte"])),
            Set("v", new(RegistryValueKind.DWord, [])),
            Set("v", null) with { Argument = "{}" },
            Set("v", null) with { Argument = "pas du json" },
        ];
        Assert.All(bad, r => Assert.Equal(ActionState.Abandoned, Execute(engine, r).State));
    }

    [Fact]
    public void Services_indispensables_refuses()
    {
        var plan = Engine().Preview(new[] { "WinDefend", "wuauserv", "rpcss", "wuauserv\0x", "service-inexistant" }
            .Select(s => new ActionRequest(ActionKind.SetServiceStartMode, s, "Disabled", "Essai", Risk.High, "Test")));
        Assert.All(plan.Items, i => Assert.NotNull(i.Refusal));
        Assert.Equal(ServiceStart.Automatic, ServiceHandler.Read("RpcSs"));
    }


    [Fact]
    public void Dossier_admin_prepare_par_un_autre_compte_refuse()
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "À lancer sans droits admin.");
        Directory.CreateDirectory(_root);
        Assert.Throws<SafetyException>(() => WindowsSafety.SecureAdminData(_root));
    }

    [Fact]
    public async Task Processus_admin_execute_puis_annule()
    {
        var entry = (await Exchange(new ExecuteCommand([new(Set("v", new(RegistryValueKind.DWord, ["1"])), """{"KeyExists":false,"Value":null}""")]))).Single();
        Assert.Equal(ActionState.Verified, entry.State);
        Assert.Equal(ActionState.Undone, (await Exchange(new UndoCommand([entry.Id]))).Single().State);
    }

    [Fact]
    public async Task Processus_admin_refuse_un_apercu_perime()
    {
        var entry = (await Exchange(new ExecuteCommand([new(Set("v", new(RegistryValueKind.DWord, ["1"])), "autre état")]))).Single();
        Assert.Equal(ActionState.Abandoned, entry.State);
        Assert.Null(Registry.CurrentUser.OpenSubKey(_key));
    }

    [Theory]
    [InlineData("""{"op":"run","command":"cmd.exe"}""")]
    [InlineData("""{"op":"undo","Ids":[],"extra":1}""")]
    [InlineData("""{"op":"space","Part":"C:\\\\Windows"}""")]
    [InlineData("""{"op":"space","Part":0}""")]
    [InlineData("""{"op":"undo"}""")]
    [InlineData("""{"op":"undo","Ids":null}""")]
    [InlineData("""{"op":"execute","Actions":[{"Before":"","Request":{"Kind":1,"Target":"","Argument":null,"Description":"","Risk":"Low","Source":""}}]}""")]
    [InlineData("pas du json")]
    public async Task Processus_admin_refuse_toute_autre_commande(string json)
    {
        var (server, client) = Connect(Environment.ProcessId);
        using (client)
        {
            var body = Encoding.UTF8.GetBytes(json);
            await client.WriteAsync(BitConverter.GetBytes(body.Length), TestContext.Current.CancellationToken);
            await client.WriteAsync(body, TestContext.Current.CancellationToken);
            var reply = await ElevatedProtocol.ReadAsync<ElevatedReply>(client, TestContext.Current.CancellationToken);
            Assert.Equal("Commande refusée.", reply.Error);
            await server.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Processus_admin_ignore_un_client_inconnu()
    {
        var (server, client) = Connect(expectedClient: 4);
        using (client)
            await server.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.False(Directory.Exists(_root)); // le moteur n'a même pas été créé
    }

    /// <summary>Une seule autorisation au lancement : le même processus admin sert plusieurs demandes, puis s'arrête avec l'interface.</summary>
    [Fact]
    public async Task Processus_admin_sert_toute_la_session()
    {
        var pipe = Guid.NewGuid().ToString("N");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var server = ElevatedServer.ServeSessionAsync(pipe, Environment.ProcessId, WindowsIdentity.GetCurrent().User!, Engine, sensors: true, stop.Token);
        Task<IReadOnlyList<JournalEntry>> Send(ElevatedCommand command) => ElevatedClient.ExchangeAsync(pipe, Environment.ProcessId, command, stop.Token);

        var entry = (await Send(new ExecuteCommand([new(Set("v", new(RegistryValueKind.DWord, ["1"])), """{"KeyExists":false,"Value":null}""")]))).Single();
        for (var i = 0; i < 2; i++) // relevés coupés puis repris, pendant la même session
            await foreach (var _ in ElevatedClient.ReceiveSensorsAsync(ElevatedServer.SensorPipe(pipe), Environment.ProcessId, stop.Token)) break;
        Assert.Equal(ActionState.Undone, (await Send(new UndoCommand([entry.Id]))).Single().State);

        Assert.False(server.IsCompleted);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => server.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Processus_admin_arrete_la_session_hors_protocole()
    {
        var pipe = Guid.NewGuid().ToString("N");
        var server = ElevatedServer.ServeSessionAsync(pipe, Environment.ProcessId, WindowsIdentity.GetCurrent().User!, Engine, sensors: false, TestContext.Current.CancellationToken);
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000, TestContext.Current.CancellationToken);
        await client.WriteAsync(new byte[] { 2, 0, 0, 0, (byte)'n', (byte)'o' }, TestContext.Current.CancellationToken);
        Assert.NotNull((await ElevatedProtocol.ReadAsync<ElevatedReply>(client, TestContext.Current.CancellationToken)).Error);
        await server.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    /// <summary>Celui d'AxoPulse ne lit pas non plus les rapports de panne ni la place de Windows : la demande ferme la session.</summary>
    [Fact]
    public async Task Processus_admin_limite_refuse_les_lectures_d_AxoCare()
    {
        var pipe = Guid.NewGuid().ToString("N");
        var server = ElevatedServer.ServeSessionAsync(pipe, Environment.ProcessId, WindowsIdentity.GetCurrent().User!, Engine, sensors: false, TestContext.Current.CancellationToken, reads: false);
        await Assert.ThrowsAsync<SafetyException>(() => ElevatedClient.ReplyAsync(pipe, Environment.ProcessId, new ReportsCommand(), TestContext.Current.CancellationToken));
        await server.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    /// <summary>L'installateur peut fermer le processus admin, mais pas au milieu d'une action.</summary>
    [Fact]
    public void Processus_admin_refuse_la_fermeture_pendant_une_action()
    {
        using (ClosingWindow.Busy()) Assert.Equal(0, ClosingWindow.Handle(0, 0x11, 0, 0));
        Assert.Equal(1, ClosingWindow.Handle(0, 0x11, 0, 0));
    }

    private (Task Server, NamedPipeClientStream Client) Connect(int expectedClient)
    {
        var pipe = Guid.NewGuid().ToString("N");
        var server = ElevatedServer.ServeAsync(pipe, expectedClient, WindowsIdentity.GetCurrent().User!, Engine, TestContext.Current.CancellationToken);
        var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        client.Connect(5000);
        return (server, client);
    }

    private async Task<IReadOnlyList<JournalEntry>> Exchange(ElevatedCommand command)
    {
        var pipe = Guid.NewGuid().ToString("N");
        var server = ElevatedServer.ServeAsync(pipe, Environment.ProcessId, WindowsIdentity.GetCurrent().User!, Engine, TestContext.Current.CancellationToken);
        var result = await ElevatedClient.ExchangeAsync(pipe, Environment.ProcessId, command, TestContext.Current.CancellationToken);
        await server.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        return result;
    }
}
