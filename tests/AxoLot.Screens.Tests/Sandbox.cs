using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Screens.Tests;

/// <summary>Dossier jetable et plateformes factices : ni journal, ni réglages, ni fichiers de l'utilisateur, ni processus admin, ni réseau.</summary>
public sealed class Sandbox : IDisposable
{
    public string Root { get; } = NativeFile.Resolve(Directory.CreateTempSubdirectory("axolot-ecrans").FullName);

    private string Data => Path.Combine(Root, "donnees");

    public string At(string relative) => Path.Combine(Root, relative);

    public int Count(string relative) => Directory.Exists(At(relative)) ? Directory.GetFiles(At(relative), "*", SearchOption.AllDirectories).Length : 0;

    public int Kept => Count(@"donnees\quarantine");

    public int KeptByAdmin => Count(@"admin\quarantine");

    /// <summary>Outils que l'écran a demandés. Aucun n'est lancé.</summary>
    public List<string> Tools { get; } = [];

    /// <summary>Remet les fichiers d'essai, pour que chaque test soit indépendant des autres.</summary>
    public void Fill()
    {
        for (var i = 0; i < 60; i++) Make($@"npm\d{i / 20}\{i:00}.bin", 1000 + i);
        for (var i = 0; i < 3; i++) Make($@"edge\f_{i}", 50_000);
        Make(@"brave\f_0", 90_000);
        Make(@"windows-temp\vieux.tmp", 400_000);
        Make(@"windows-temp\actif\gros.bin", 150_000_000, days: 1);
        Make(@"temp-admin\vieux.log", 5_000_000);
        Make(@"temp-admin\installation\b.cab", 7_000_000);
        Make(@"temp-admin\recent.log", 9_000_000, days: 1);
        foreach (var package in new[] { @"alpha\1.0.0", @"beta\2.0.0" })
            foreach (var file in new[] { ".nupkg.metadata", @"lib\a.dll", @"lib\b.dll" }) Make($@"nuget-packages\{package}\{file}", 40_000);
        Make(@"disque\perso\film.mkv", 5_000_000);
        Make(@"disque\perso\projet\.git\objet.pack", 6_000_000);
        Make(@"disque\jeu\niveau.pak", 8_000_000);
        for (var i = 0; i < 3; i++) Make($@"disque\perso\copies\{"abc"[i]}.bin", 2_000_000, days: i == 1 ? 90 : 40);
        Make(@"telechargements\installateur.msi", 3_000_000, days: 90);
        Make(@"telechargements\photos\a.jpg", 900_000, days: 60);
        Make(@"telechargements\photos\b.jpg", 800_000, days: 60);
    }

    /// <summary>Écrans qui parcourent un disque ou les dossiers personnels, sur le dossier jetable.</summary>
    public AxoLot.UI.Page[] Pages =>
    [
        new(Disk, Icons.Disk, Menus.Storage, () => new DiskView(null, [(At("disque"), "Disque d'essai")], [At(@"disque\perso")])),
        new(Copies, Icons.Copy, Menus.Storage, () => new DuplicatesView([At(@"disque\perso")])),
    ];

    public const string Disk = "Disque d'essai", Copies = "Doublons d'essai";

    private void Make(string relative, long size, int days = 30)
    {
        var path = At(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var file = File.Create(path)) file.SetLength(size);
        File.SetCreationTime(path, DateTime.Now.AddDays(-days));
        File.SetLastWriteTime(path, DateTime.Now.AddDays(-days));
    }

    private static CleaningRule Rule(string id, string category, int days = 0, params string[] processes) =>
        new(id, category, ["x"], [], days, processes, Risk.Low, true, "https://exemple.test", "Essai");

    /// <summary>Mêmes moteur, gestionnaires et analyse que la version livrée, sur le dossier jetable.</summary>
    public void UseFakes()
    {
        WindowsSafety.UseWindowsSqlite();
        UpdateCheck.Shared = new(Data);
        CleaningRule[] rules = [Rule("npm", "Dev"), Rule("edge", "Browsers"), Rule("brave", "Browsers", 0, Process.GetCurrentProcess().ProcessName), Rule("windows-temp", "Windows", 7),
            Rule("nuget-packages", "Dev") with { Risk = Risk.Medium, Selected = false, Whole = true, Marker = ".nupkg.metadata" }];
        string Folder(CleaningRule r) => At(r.Id) + (r.Whole ? @"\*\*" : "");
        var quarantine = Path.Combine(Data, "quarantine");
        var now = DateTimeOffset.Now;
        SafetyEngine Admin() => new(At("admin"), [new QuarantineHandler([At("temp-admin")], At(@"admin\quarantine")), new FakeTool(Tools), Handler(admin: true)]);
        PowerHandler Handler(bool admin) => new(t => Power.GetValueOrDefault(t.ToString()), (t, v) => Power[t.ToString()] = v, admin);

        CareModule.Platform = WindowsSafety.Platform with
        {
            Simulation = new(Data),
            CreateUserEngine = () => new(Data, [new QuarantineHandler([.. rules.Where(r => !r.Whole).Select(Folder)], quarantine), new FolderQuarantineHandler(rules.Where(r => r.Whole).Select(r => (Folder(r), r.Marker)), quarantine), new QuarantineHandler([At("telechargements"), At(@"disque\perso")], quarantine, kind: ActionKind.QuarantineChosen),
                new QuarantineHandler([At(@"disque\perso")], quarantine, kind: ActionKind.QuarantineDuplicate)]),
            PreviewAdmin = r => Admin().Preview(r), AdminJournal = () => Admin().Journal, ExecuteAdmin = (plan, _) => Task.FromResult(Admin().Execute(plan.Confirm())),
            UndoAdmin = ids => Task.FromResult(Admin().Undo(ids)), PurgeAdmin = ids => Task.FromResult(Admin().Purge(ids)),
            Space = part => Task.FromResult(part switch
            {
                SpacePart.WindowsTemp => WindowsSpace.Read(Admin(), At("temp-admin")),
                SpacePart.DeliveryCache => new(null, false, []),
                _ => Tools.Count == 0 ? new(3L << 30, true, []) : new SpaceFacts(1L << 30, false, []),
            }),
            Rules = rules, Scan = r => CleaningScanner.Scan(r, [Folder(r)], DateTime.UtcNow),
            Startup = () => [new("Essai", "essai.exe", @"C:\essai.exe", true, "Éditeur", SignatureState.Valid, true, false, "x")],
            Bin = new(() => new(123_000_000, 12), "x", "https://exemple.test"),
            Personal = () => [new(null, 30, OldDownloads.Find(At("telechargements"), DateTime.UtcNow.AddDays(-30)))],
            OldSystem = new(() => true, _ => 61_647_800_000, () => { }), Reveal = _ => { },
        };
        PulseModule.Platform = WindowsPulse.Platform("", "") with
        {
            UserData = Data, Facts = () => new("PC d'essai", "Processeur d'essai", 8, 16L << 30, "Windows 11", "1.0"), Read = Sensors,
            Full = new(_ => throw new NotSupportedException(), () => false, () => throw new NotSupportedException()),
            Programs = new(() => [new("Programme d'essai", "essai", 1, 12, 500 << 20, 3)], "Taskmgr.exe"), 
            Power = new(() => PowerChoices().State, PowerChoices, t => Power.GetValueOrDefault(t), () => new(Data, [Handler(admin: false)]),
                r => Admin().Preview(r), (plan, _) => Task.FromResult(Admin().Execute(plan.Confirm())), () => Admin().Journal),
        };
        HomeModule.Platform = WindowsHome.Platform with
        {
            Events = (_, _) =>
            [
                new(now.AddDays(-3), EventKind.Program, "p", "Programme d'essai 2.0", "", "Essai", Subject: "Programme d'essai"),
                new(now.AddDays(-2), EventKind.Crash, "c", "Arrêt d'essai", "", "Essai", Crash: new(0x9F, [3, 0, 0, 0], now.AddDays(-2))),
            ],
            Programs = () => [], AdminReports = () => Task.FromResult<IReadOnlyList<PcEvent>>([]), Driver = name => new(name, null, null, null),
            Ssds = () => [new("SSD d'essai", "1", 0, 3, 100, 10, 12.5, 2000, 0)], Batteries = () => [new("Batterie d'essai", 60_000, 55_000, 120, [])],
        };
    }

    private static readonly Guid Plan = new("381b4222-f694-41f0-9685-ff5bb260df2e");

    private static readonly Dictionary<PowerSetting, int[]> Usual = new() { [PowerSetting.Preference] = [33, 33], [PowerSetting.Minimum] = [5, 5], [PowerSetting.Maximum] = [100, 100], [PowerSetting.Boost] = [2] };

    /// <summary>Réglages d'alimentation factices, sous la forme du journal. Bien réglés sur secteur, oubliés sur batterie.</summary>
    public ConcurrentDictionary<string, string> Power { get; } = new(new[] { false, true }.SelectMany(b => Usual.Select(u => KeyValuePair.Create(new PowerTarget(u.Key, b, Plan).ToString(), PowerTarget.Text(u.Value)))
        .Append(new(new PowerTarget(PowerSetting.Mode, b, null).ToString(), b ? "BestPerformance" : "Balanced"))).Append(new(PowerTarget.Throttling.ToString(), PowerTarget.NotSet)));

    /// <summary>Faux : comme sous Windows 10, ou avec un mode que Windows ne saurait pas remettre.</summary>
    public bool ModeCanBeSet { get; set; } = true;

    private PowerChoices PowerChoices()
    {
        Dictionary<(PowerMode Mode, PowerSetting), int[]> byMode = new() { [(PowerMode.Efficiency, PowerSetting.Preference)] = [60, 60], [(PowerMode.BestPerformance, PowerSetting.Preference)] = [25, 25] };
        int[] Read(PowerSetting setting, bool battery) => PowerTarget.Numbers(Power[new PowerTarget(setting, battery, Plan).ToString()])!;
        PowerSide Side(bool battery)
        {
            var mode = Enum.Parse<PowerMode>(Power[new PowerTarget(PowerSetting.Mode, battery, null).ToString()]);
            var preference = byMode.TryGetValue((mode, PowerSetting.Preference), out var set) ? new PowerValue(set, true) : new(Read(PowerSetting.Preference, battery));
            return new(mode, preference, new(Read(PowerSetting.Minimum, battery)), new(Read(PowerSetting.Maximum, battery)), new(Read(PowerSetting.Boost, battery)));
        }
        PowerOptions Options(bool battery) => new(Usual.Keys.ToDictionary(s => s, s => Read(s, battery)), Usual, byMode, ModeCanBeSet);
        return new(Plan, new("Utilisation normale", ModeApplies: true, OnBattery: false, Side(false), Side(true), Power[PowerTarget.Throttling.ToString()] == PowerTarget.TurnedOff), Options(false), Options(true));
    }

    private static async IAsyncEnumerable<SensorFrame> Sensors([EnumeratorCancellation] CancellationToken cancel)
    {
        while (true)
        {
            yield return new(DateTimeOffset.Now,
            [
                new("/cpu/t", "Processeur d'essai", HardwareKind.Cpu, "CPU Package", SensorUnit.Temperature, 55),
                new("/cpu/l", "Processeur d'essai", HardwareKind.Cpu, "CPU Total", SensorUnit.Load, 12),
                new("/gpu/t", "NVIDIA d'essai", HardwareKind.Gpu, "GPU Core", SensorUnit.Temperature, null),
                new("/mem/l", "Mémoire", HardwareKind.Memory, "Memory", SensorUnit.Load, 40),
            ], GpuPaused: false);
            await Task.Delay(500, cancel);
        }
    }

    public void Dispose() => Directory.Delete(Root, true);

    private sealed class FakeTool(List<string> launched) : IActionHandler
    {
        public ActionKind Kind => ActionKind.RunTool;
        public Reversibility Reversibility => Reversibility.None;
        public Snapshot Capture(ActionRequest request) => new("", 0);
        public string? Prepare(string id, ActionRequest request) => null;
        public void Execute(JournalEntry entry) => launched.Add(entry.Request.Target);
        public void Undo(JournalEntry entry) => throw new NotSupportedException();
        public void Purge(JournalEntry entry) => throw new NotSupportedException();
        public ActualState Inspect(JournalEntry entry) => launched.Contains(entry.Request.Target) ? ActualState.After : ActualState.Before;
    }
}
