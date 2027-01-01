// Outil de test, jamais distribué.
//   crash <dossier> <execute|undo|purge> <étape> : se tue brutalement à l'étape donnée
//   jonction <dossier> : active la protection du processus admin, puis tente de passer par cette jonction
//   uac : essai réel du processus administrateur sur un fichier factice de Windows\Temp
//   capteurs <limites|complets> <relevés> : affiche les mesures, sans rien modifier
//   lectures : lit le système par chaque interface de Windows et affiche le détail, sans rien modifier. À comparer entre deux publications
//   misesajour [identifiant] : liste les mises à jour de Windows, ou en installe une par le même chemin que les pilotes. Installer est réservé à une VM
//   service <nom> : change puis rétablit le démarrage d'un service. Réservé à une VM
//   action <type> <cible> <valeur|-> [annuler] : joue une action réelle par le moteur. Réservé à une VM
//   suite <annuler|purger> <id> : annule ou purge plus tard, par exemple après un redémarrage
//   place [composants|distribution|temp] : mesure la place tenue par Windows, puis la rend. Réservé à une VM dès qu'une partie est nommée
//   paquets <nuget-packages|cargo> <faux profil> [retirer|remettre|purger] : liste les paquets d'un faux profil, ou agit dessus. Ne touche jamais au vrai
//   alimentation : change, compare à powercfg, puis annule chaque réglage d'alimentation. Réservé à une VM
//   freinage : change puis rétablit le freinage en arrière-plan par le processus admin, puis lui demande ce qu'il doit refuser. Réservé à une VM
//   confidentialite : allume puis annule chaque réglage. Réservé à une VM
using System.Diagnostics;
using AxoLot.Core;
using AxoLot.Windows;

// Copié sous le nom AxoPulse.exe, cet outil a le même processus admin limité que lui.
var scope = Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "AxoPulse" ? AdminScope.Power : AdminScope.All;
if (ElevatedServer.TryRun(args, scope, sensors: true, out var code)) return code;

if (args is ["crash", var root, var operation, var step])
{
    var engine = Sandbox.Engine(root);
    if (operation != "execute") engine.Execute(engine.Preview(Sandbox.Requests(root)).Confirm());
    var ids = engine.Journal.Recent(100).Select(e => e.Id).ToArray();
    engine.Checkpoint = s => { if (s == step) Process.GetCurrentProcess().Kill(); };
    switch (operation)
    {
        case "execute": engine.Execute(engine.Preview(Sandbox.Requests(root)).Confirm()); break;
        case "undo": engine.Undo(ids); break;
        case "purge": engine.Purge(ids); break;
    }
    return 2; // l'étape n'a jamais été atteinte
}

if (args is ["jonction", var link])
{
    var inside = Path.Combine(link, "a.txt");
    if (!File.Exists(inside)) return 2; // la jonction doit marcher avant la protection
    if (!ElevatedServer.BlockUntrustedJunctions()) return 3;
    if (File.Exists(inside)) return 4;
    try { Directory.CreateDirectory(Path.Combine(link, "sous")); return 5; }
    catch (IOException) { }
    // Les outils lancés par le processus admin sont protégés aussi.
    using var tool = Process.Start(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/c", "type", inside]);
    tool.WaitForExit();
    return tool.ExitCode == 0 ? 6 : 0;
}

if (args is ["uac"])
{
    var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", $"axolot-essai-{Guid.NewGuid():N}.tmp");
    File.WriteAllText(file, "fichier factice AxoLot");
    ActionRequest request = new(ActionKind.QuarantineFile, file, null, "Essai administrateur", Risk.Low, "Test AxoLot");
    // Aperçu local : même règle que le processus élevé, sans droits admin.
    var preview = new QuarantineHandler([Path.GetDirectoryName(file)!], Path.Combine(Path.GetTempPath(), "AxoLot-essai-uac"));
    var plan = new Plan([new(request, Reversibility.Full, preview.Capture(request), null)]);
    try
    {
        var done = (await ElevatedClient.ExecuteAsync(plan)).Single();
        Console.WriteLine($"quarantaine : {done.State} {done.Error} ; original présent : {File.Exists(file)}");
        Console.WriteLine($"journal admin lisible sans droits : {WindowsSafety.OpenAdminJournal()!.Find(done.Id)!.State}");
        try { File.WriteAllText(done.Backup! + ".x", ""); Console.WriteLine("ÉCHEC : quarantaine admin modifiable"); }
        catch (UnauthorizedAccessException) { Console.WriteLine("quarantaine admin protégée : oui"); }
        var undone = (await ElevatedClient.UndoAsync([done.Id])).Single();
        Console.WriteLine($"annulation : {undone.State} {undone.Error} ; contenu : {File.ReadAllText(file)}");
        return 0;
    }
    catch (SafetyException e)
    {
        Console.WriteLine(e.Message);
        return 3;
    }
    finally
    {
        File.Delete(file);
        Directory.Delete(Path.Combine(Path.GetTempPath(), "AxoLot-essai-uac"));
    }
}
if (args is ["service", var service])
{
    var handler = new ServiceHandler();
    var start = ServiceHandler.Read(service);
    var wanted = start == ServiceStart.Disabled ? ServiceStart.Manual : ServiceStart.Disabled;
    ActionRequest request = new(ActionKind.SetServiceStartMode, service, wanted.ToString(), "Essai de service", Risk.Low, "Test AxoLot");
    var done = (await ElevatedClient.ExecuteAsync(new Plan([new(request, Reversibility.Full, handler.Capture(request), null)]))).Single();
    Console.WriteLine($"{service} : {start} > {ServiceHandler.Read(service)} ; {done.State} {done.Error}");
    var undone = (await ElevatedClient.UndoAsync([done.Id])).Single();
    Console.WriteLine($"annulation : {undone.State} {undone.Error} ; {ServiceHandler.Read(service)}");
    return ServiceHandler.Read(service) == start ? 0 : 3;
}
if (args is ["action", var kind, var target, var argument, ..])
{
    ActionRequest request = new(Enum.Parse<ActionKind>(kind), target, argument == "-" ? null : argument, $"Essai {kind}", Risk.Low, "Test AxoLot");
    return await Play([request], undo: args is [.., "annuler"]);
}
if (args is ["suite", var next, var entryId])
{
    var local = WindowsSafety.CreateUserEngine();
    var user = local.Journal.Find(entryId) is not null;
    Show(next == "purger" ? user ? local.Purge([entryId]) : await ElevatedClient.PurgeAsync([entryId])
        : user ? local.Undo([entryId]) : await ElevatedClient.UndoAsync([entryId]));
    return 0;
}
if (args is ["place", ..])
{
    async Task<SpaceFacts> Measure(SpacePart part)
    {
        var watch = Stopwatch.StartNew();
        var facts = await ElevatedClient.ReadSpaceAsync(part);
        Console.WriteLine($"{part} : {(facts.Size is { } size ? $"{size / 1048576d:N1} Mo" : "non disponible")} ; à retirer : {facts.Worth} ; fichiers : {facts.Files.Length} ; {watch.Elapsed.TotalSeconds:N0} s");
        return facts;
    }
    if (args is ["place"])
    {
        foreach (var each in Enum.GetValues<SpacePart>()) await Measure(each);
        return 0;
    }
    var part = args[1] switch { "composants" => SpacePart.ComponentCleanup, "distribution" => SpacePart.DeliveryCache, _ => SpacePart.WindowsTemp };
    var measured = await Measure(part);
    var clean = Stopwatch.StartNew();
    if (part != SpacePart.WindowsTemp) await Play([new(ActionKind.RunTool, part.ToString(), null, $"Essai {part}", Risk.Low, "Test AxoLot")], undo: false);
    else
    {
        var moved = await ElevatedClient.ExecuteAsync(WindowsSpace.Quarantine(measured, "Essai temp"));
        var ids = moved.Where(e => e.State == ActionState.Verified).Select(e => e.Id).ToArray();
        Console.WriteLine($"en quarantaine : {ids.Length} sur {moved.Count}");
        foreach (var reason in moved.Where(e => e.Error is not null).GroupBy(e => e.Error!.Replace(e.Request.Target, "…"))) Console.WriteLine($"  {reason.Count()} × {reason.Key}");
        var half = ids.Length / 2;
        Console.WriteLine($"remis en place : {(await ElevatedClient.UndoAsync(ids[..half])).Count(e => e.State == ActionState.Undone)} sur {half}");
        Console.WriteLine($"purgés : {(await ElevatedClient.PurgeAsync(ids[half..])).Count(e => e.State == ActionState.Purged)} sur {ids.Length - half}");
    }
    Console.WriteLine($"durée : {clean.Elapsed.TotalSeconds:N0} s");
    await Measure(part);
    return 0;
}
if (args is ["paquets", var rule, var fake, ..])
{
    var profile = NativeFile.Resolve(fake);
    var engine = Sandbox.PackageEngine(profile);
    var kept = engine.Journal.WithStates(ActionState.Verified).Select(e => e.Id).ToArray();
    var watch = Stopwatch.StartNew();
    if (args is [.., "remettre"]) Show(engine.Undo(kept));
    else if (args is [.., "purger"]) Show(engine.Purge(kept));
    else
    {
        var plan = engine.Preview(Sandbox.Packages(profile, rule));
        foreach (var item in plan.Items) Console.WriteLine($"{Path.GetRelativePath(profile, item.Request.Target)} : {item.Snapshot?.Size / 1024} Ko {item.Refusal}");
        if (args is [.., "retirer"]) Show(engine.Execute(plan.Confirm()));
    }
    Console.WriteLine($"durée : {watch.Elapsed.TotalSeconds:N1} s");
    return 0;
}
if (args is ["alimentation"])
{
    if (PowerReader.Choices() is not { } choices) return 2;
    Console.WriteLine($"plan : {choices.State.Plan} ; modes suivis : {choices.State.ModeApplies} ; mode modifiable : {choices.Mains.CanSetMode} ; droits admin : {Environment.IsPrivilegedProcess}");
    foreach (var (setting, values) in choices.Mains.Default) Console.WriteLine($"  {setting} : plan {PowerTarget.Text(choices.Mains.Plan[setting])}, origine de Windows {PowerTarget.Text(values)}");
    foreach (var (key, values) in choices.Mains.ByMode) Console.WriteLine($"  {key.Mode} fixe {key.Setting} : {PowerTarget.Text(values)}");
    WindowsSafety.UseWindowsSqlite();
    var folder = Directory.CreateTempSubdirectory("axolot-alimentation").FullName;
    var simulated = false;
    SafetyEngine power = new(folder, [new PowerHandler()]) { Simulated = () => simulated };
    var bad = 0;
    void Expect(bool fine, string what) { Console.WriteLine($"{(fine ? "ok   " : "ÉCHEC")} {what}"); if (!fine) bad++; }
    ActionRequest Wanted(PowerTarget target, string value) => new(ActionKind.SetPowerSetting, target.ToString(), value, "Essai", Risk.Low, "Test AxoLot");
    JournalEntry Set(PowerTarget target, string value) => power.Execute(power.Preview([Wanted(target, value)]).Confirm()).Single();
    // Alias officiels : powercfg /aliases. Le mode n'a pas d'option : relu dans le registre.
    string Tool(params string[] arguments)
    {
        using var tool = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), arguments) { RedirectStandardOutput = true, CreateNoWindow = true })!;
        var text = tool.StandardOutput.ReadToEnd();
        tool.WaitForExit();
        return text;
    }
    string Seen(PowerTarget target)
    {
        if (target.Setting == PowerSetting.Mode)
            return Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", target.Battery ? "ActiveOverlayDcPowerScheme" : "ActiveOverlayAcPowerScheme", null) as string ?? Guid.Empty.ToString(); // absent : mode jamais changé
        var alias = target.Setting switch { PowerSetting.Preference => "PERFEPP", PowerSetting.Minimum => "PROCTHROTTLEMIN", PowerSetting.Maximum => "PROCTHROTTLEMAX", _ => "PERFBOOSTMODE" };
        var numbers = System.Text.RegularExpressions.Regex.Matches(Tool("/qh", "SCHEME_CURRENT", "SUB_PROCESSOR", alias), "0x([0-9a-f]{8})").Select(m => Convert.ToInt32(m.Groups[1].Value, 16)).ToArray();
        return (target.Battery ? numbers[^1] : numbers[^2]).ToString();
    }

    foreach (var battery in new[] { false, true })
        foreach (var (setting, value) in new[] { (PowerSetting.Mode, "Efficiency"), (PowerSetting.Mode, "BestPerformance"), (PowerSetting.Preference, "61"), (PowerSetting.Minimum, "37"), (PowerSetting.Maximum, "83"), (PowerSetting.Boost, "0") })
        {
            PowerTarget item = new(setting, battery, setting == PowerSetting.Mode ? null : choices.Plan);
            if (PowerReader.Current(item) is not { } before) { Expect(setting == PowerSetting.Mode && !choices.Mains.CanSetMode, $"{item} : non disponible"); continue; }
            var wanted = setting == PowerSetting.Mode ? value : string.Join('/', before.Split('/').Select(_ => value));
            var seen = Seen(item);
            simulated = true;
            try { Set(item, wanted); Expect(false, $"{item} : la simulation a laissé passer"); }
            catch (SafetyException) { Expect(PowerReader.Current(item) == before, $"{item} : simulation sans écriture"); }
            simulated = false;
            var done = Set(item, wanted);
            var (after, tool) = (PowerReader.Current(item), Seen(item));
            Expect(done.State == ActionState.Verified && after == wanted && (setting == PowerSetting.Mode ? tool != seen : tool == value), $"{item} : {before} > {after}, vu par Windows {seen} > {tool} {done.Error}");
            var undone = power.Undo([done.Id]).Single();
            Expect(undone.State == ActionState.Undone && PowerReader.Current(item) == before && Seen(item) == seen, $"{item} : annulé, {PowerReader.Current(item)}, vu par Windows {Seen(item)} {undone.Error}");
        }

    // Dérive : une autre commande passe derrière AxoLot.
    PowerTarget drifting = new(PowerSetting.Preference, false, choices.Plan);
    var origin = PowerReader.Current(drifting)!;
    var set = Set(drifting, string.Join('/', origin.Split('/').Select(_ => "35")));
    Tool("/setacvalueindex", "SCHEME_CURRENT", "SUB_PROCESSOR", "PERFEPP", "34");
    var mark = PowerMark.Read(power.Journal.OfKind(ActionKind.SetPowerSetting), t => PowerReader.Current(PowerTarget.Parse(t)!)).Single();
    Expect(mark.Drifted && mark.Origin == origin, $"dérive vue : posé {mark.Set}, trouvé {mark.Current}, origine {mark.Origin}");
    Expect(power.Undo([set.Id]).Single().State != ActionState.Undone, "l'annulation refuse la valeur changée");
    Expect(Set(drifting, mark.Origin).State == ActionState.Verified && PowerReader.Current(drifting) == origin, $"retour à l'origine : {PowerReader.Current(drifting)}");

    foreach (var (item, value) in new[] { (drifting.ToString(), "101"), (drifting.ToString(), "-1"), ("Mains|Mode", "BetterPerformance"), ($"Mains|Cooling|{choices.Plan}", "1"), ($"Mains|Preference|{Guid.NewGuid()}", "50") })
        Expect(power.Preview([new(ActionKind.SetPowerSetting, item, value, "Essai", Risk.Low, "Test AxoLot")]).Items.Single().Refusal is { } refusal, $"refusé : {item} = {value}");
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    Directory.Delete(folder, true);
    Console.WriteLine($"écarts : {bad}");
    return bad;
}
if (args is ["freinage"])
{
    var bad = 0;
    void Expect(bool fine, string what) { Console.WriteLine($"{(fine ? "ok   " : "ÉCHEC")} {what}"); if (!fine) bad++; }
    string Seen()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling");
        return key is null ? "clé absente" : $"PowerThrottlingOff={key.GetValue("PowerThrottlingOff") ?? "absent"}";
    }
    // Aperçu forgé : rien n'est contrôlé de ce côté, seul le processus admin peut refuser.
    async Task<JournalEntry> Force(ActionKind kind, string item, string? value, string before) =>
        (await ElevatedClient.ExecuteAsync(new Plan([new(new(kind, item, value, "Essai", Risk.Low, "Test AxoLot"), Reversibility.Full, new(before, 0), null)]))).Single();

    var (item, was) = (PowerTarget.Throttling.ToString(), PowerReader.Current(PowerTarget.Throttling)!);
    var seen = Seen();
    Console.WriteLine($"processus admin : {scope} ; départ : {was}, {seen} ; interface admin : {Environment.IsPrivilegedProcess}");
    try { new PowerHandler(admin: true).Execute(new("x", "x", DateTimeOffset.Now, new(ActionKind.SetPowerSetting, item, "1", "", Risk.Low, ""), Reversibility.Full, was, null, 0, ActionState.Prepared, null)); Expect(Environment.IsPrivilegedProcess, "écriture directe sans droits admin"); }
    catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { Expect(true, $"écriture directe refusée par Windows, {Seen()}"); }

    var on = await Force(ActionKind.SetPowerSetting, item, was == "1" ? "NotSet" : "1", was);
    Expect(on.State == ActionState.Verified && PowerReader.Current(PowerTarget.Throttling) != was, $"appliqué : {Seen()} {on.Error}");
    var undone = (await ElevatedClient.UndoAsync([on.Id])).Single();
    Expect(undone.State == ActionState.Undone && Seen() == seen, $"annulé : {Seen()} {undone.Error}");

    foreach (var (action, aim, value) in new (ActionKind, string, string?)[]
    {
        (ActionKind.SetPowerSetting, item, "2"), (ActionKind.SetPowerSetting, "Mains|Mode", "Efficiency"), (ActionKind.SetPowerSetting, item + "|x", "1"),
        (ActionKind.SetServiceStartMode, "Spooler", "Disabled"), (ActionKind.RunTool, "ComponentCleanup", null), (ActionKind.QuarantineFile, @"C:\Windows\Temp\x", null),
        (ActionKind.SetRegistryValue, @"HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling|PowerThrottlingOff", """{"Kind":4,"Data":["1"]}"""),
    })
    {
        // Le moteur complet connaît les autres actions : ici, seuls les réglages d'alimentation y sont jugés.
        if (scope == AdminScope.All && action != ActionKind.SetPowerSetting) continue;
        var refused = await Force(action, aim, value, "x");
        Expect(refused.State == ActionState.Abandoned, $"refusé : {action} {aim} = {value} : {refused.Error}");
    }
    if (scope == AdminScope.Power)
    {
        try { await ElevatedClient.ReadReportsAsync(); Expect(false, "les rapports de panne ont été lus"); }
        catch (SafetyException e) { Expect(true, $"rapports de panne refusés : {e.Message}"); }
    }
    Expect(Seen() == seen, $"arrivée : {Seen()}");
    Console.WriteLine($"écarts : {bad}");
    return bad;
}
if (args is ["confidentialite"])
{
    var bad = 0;
    foreach (var setting in PrivacySetting.All)
    {
        var before = setting.IsPrivate();
        Console.WriteLine($"== {setting.Id} : {before}");
        bad += await Play([.. setting.Set(!before, setting.Id)], undo: true);
        if (setting.IsPrivate() != before) { Console.WriteLine("ÉCART après annulation"); bad++; }
    }
    return bad;
}
if (args is ["lectures"])
{
    WindowsSafety.UseWindowsSqlite();
    var failed = 0;
    void Read(string name, Func<IEnumerable<object?>> read)
    {
        try
        {
            var lines = read().Select(l => l is ScheduledTask task ? task with { NextRun = null } : l).ToList(); // l'heure suivante change d'une lecture à l'autre
            Console.WriteLine($"# {name} : {lines.Count}");
            foreach (var line in lines) Console.WriteLine($"{name}\t{line}");
        }
        catch (Exception e) { failed++; Console.WriteLine($"# {name} : ÉCHEC {e.GetType().Name} {e.Message}"); }
    }
    Read("services", Inventory.Services);
    Read("pilotes", Inventory.Drivers);
    Read("périphériques en erreur", Inventory.Problems);
    Read("matériel", () => DriverUpdates.Devices().Select(d => $"{d.Driver} {string.Join(' ', d.HardwareIds)} | {string.Join(' ', d.CompatibleIds)}"));
    Read("sécurité", SecurityStatus.Read);
    Read("pare-feu", FirewallRules.Read);
    Read("tâches", ScheduledTasks.Read);
    Read("démarrage", StartupPrograms.Read);
    Read("raccourcis", Shortcuts.Find);
    Read("règles de nettoyage", () => CleaningRules.All);
    Read("SSD", WearReader.Ssds);
    Read("batteries", WearReader.Batteries);
    Read("programmes", InstalledPrograms.Read);
    Read("PC", () => [SystemInfo.Read()]);
    Read("redémarrage attendu", () => [DriverUpdates.RestartNeeded]);
    return failed;
}

if (args is ["misesajour"])
{
    foreach (var line in DriverUpdates.SearchSoftware(u => $"{u.Child("Identity")["UpdateID"]} {(decimal)u["MaxDownloadSize"]! / 1048576:n0} Mo {u["Title"]}")) Console.WriteLine(line);
    return 0;
}
if (args is ["misesajour", var update])
{
    var restart = DriverUpdates.Install(Guid.Parse(update), "Software", u => Console.WriteLine(u["Title"]), () => Console.WriteLine("installation"), (phase, percent) => Console.WriteLine($"{phase} {percent}"));
    Console.WriteLine($"installée, redémarrage : {restart}");
    return 0;
}

if (args is ["capteurs", var mode, var count])
{
    var frames = mode == "complets" ? ElevatedClient.ReadSensorsAsync(default) : SensorReader.ReadLocalAsync(default);
    var left = int.Parse(count);
    await foreach (var frame in frames)
    {
        if (--left > 0) continue;
        foreach (var r in frame.Readings) Console.WriteLine($"{r.Id}\t{r.Hardware}\t{r.Name}\t{r.Unit}\t{r.Value}");
        return 0;
    }
}
return 1;

static void Show(IEnumerable<JournalEntry> entries)
{
    foreach (var e in entries) Console.WriteLine($"{e.Id} {e.Request.Kind} {e.Request.Target} : {e.State} {e.Reversibility} {e.Error}");
}

static async Task<int> Play(IReadOnlyList<ActionRequest> requests, bool undo)
{
    var engine = WindowsSafety.CreateUserEngine();
    var admin = requests[0].Kind is ActionKind.SetServiceStartMode or ActionKind.RunTool or ActionKind.ResetUpdateCache or ActionKind.SetTaskEnabled
        || requests[0].Kind == ActionKind.SetRegistryValue && requests[0].Target.StartsWith("HKLM", StringComparison.Ordinal);
    var plan = admin ? WindowsSafety.PreviewAdmin(requests) : engine.Preview(requests);
    foreach (var i in plan.Items.Where(i => i.Refusal is not null)) Console.WriteLine($"refus : {i.Request.Target} : {i.Refusal}");
    if (plan.Items.All(i => i.Refusal is not null)) return 4;
    try
    {
        var done = admin ? await ElevatedClient.ExecuteAsync(plan) : engine.Execute(plan.Confirm());
        Show(done);
        if (!undo) return done.All(e => e.State == ActionState.Verified) ? 0 : 3;
        var ids = done.Select(e => e.Id).Reverse().ToArray();
        var undone = admin ? await ElevatedClient.UndoAsync(ids) : engine.Undo(ids);
        Show(undone);
        return undone.All(e => e.State == ActionState.Undone) ? 0 : 3;
    }
    catch (SafetyException e) { Console.WriteLine($"arrêt : {e.Message}"); return 3; }
}

namespace AxoLot.Windows
{
    /// <summary>Moteur isolé dans un dossier factice.</summary>
    internal static class Sandbox
    {
        public static string Zone(string root) => Path.Combine(root, "zone");

        public static SafetyEngine Engine(string root)
        {
            WindowsSafety.UseWindowsSqlite();
            Directory.CreateDirectory(Zone(root));
            return new(Path.Combine(root, "data"), [new QuarantineHandler([Zone(root)], Path.Combine(root, "data", "quarantine"))]);
        }

        public static ActionRequest Quarantine(string path) =>
            new(ActionKind.QuarantineFile, path, null, "Essai", Risk.Low, "Test");

        /// <summary>Moteur des paquets de développement, avec les vraies règles, sur un faux profil.</summary>
        public static SafetyEngine PackageEngine(string profile)
        {
            WindowsSafety.UseWindowsSqlite();
            var data = Path.Combine(profile, "data");
            return new(data, [new FolderQuarantineHandler(CleaningRules.All.Where(r => r.Whole).SelectMany(r => Paths(profile, r).Select(p => (p, r.Marker))), Path.Combine(data, "quarantine"))]);
        }

        public static ActionRequest[] Packages(string profile, string id)
        {
            var rule = CleaningRules.All.Single(r => r.Id == id);
            return [.. CleaningScanner.Scan(rule, Paths(profile, rule), DateTime.UtcNow).Select(f => Package(f.Path))];
        }

        public static ActionRequest Package(string path) => new(ActionKind.QuarantineFolder, path, null, "Essai", Risk.Medium, "Test");

        private static IEnumerable<string> Paths(string profile, CleaningRule rule) =>
            rule.Paths.Select(p => p.Replace("%NUGET%", Path.Combine(profile, ".nuget")).Replace("%CARGO%", Path.Combine(profile, ".cargo")));

        public static IEnumerable<ActionRequest> Requests(string root) =>
            Directory.GetFiles(Zone(root), "*", SearchOption.AllDirectories).Order().Select(Quarantine);
    }
}
