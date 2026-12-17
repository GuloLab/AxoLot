// Outil de test, jamais distribué.
//   crash <dossier> <execute|undo|purge> <étape> : se tue brutalement à l'étape donnée
//   uac : essai réel du processus administrateur sur un fichier factice de Windows\Temp
//   capteurs <limites|complets> <relevés> : affiche les mesures, sans rien modifier
//   service <nom> : change puis rétablit le démarrage d'un service. Réservé à une VM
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

        public static IEnumerable<ActionRequest> Requests(string root) =>
            Directory.GetFiles(Zone(root), "*", SearchOption.AllDirectories).Order().Select(Quarantine);
    }
}
