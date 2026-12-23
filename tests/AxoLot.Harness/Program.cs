// Outil de test, jamais distribué.
//   crash <dossier> <execute|undo|purge> <étape> : se tue brutalement à l'étape donnée
//   jonction <dossier> : active la protection du processus admin, puis tente de passer par cette jonction
//   uac : essai réel du processus administrateur sur un fichier factice de Windows\Temp
//   capteurs <limites|complets> <relevés> : affiche les mesures, sans rien modifier
//   service <nom> : change puis rétablit le démarrage d'un service. Réservé à une VM
//   action <type> <cible> <valeur|-> [annuler] : joue une action réelle par le moteur. Réservé à une VM
//   suite <annuler|purger> <id> : annule ou purge plus tard, par exemple après un redémarrage
//   place [composants|distribution|temp] : mesure la place tenue par Windows, puis la rend. Réservé à une VM dès qu'une partie est nommée
//   paquets <nuget-packages|cargo> <faux profil> [retirer|remettre|purger] : liste les paquets d'un faux profil, ou agit dessus. Ne touche jamais au vrai
//   confidentialite : allume puis annule chaque réglage. Réservé à une VM
using System.Diagnostics;
using AxoLot.Core;
using AxoLot.Windows;

if (ElevatedServer.TryRun(args, actions: true, sensors: true, out var code)) return code;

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
