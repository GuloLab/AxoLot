using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <param name="Command">Programme lancé, ou null si la tâche appelle un composant de Windows.</param>
/// <param name="Title">Nom lisible lu dans le fichier du programme.</param>
public sealed record ScheduledTask(string Path, bool Enabled, string? Author, string? Command, DateTime? NextRun, string? Title = null);

/// <summary>Planificateur de tâches de Windows, lu par son interface officielle.</summary>
public static class ScheduledTasks
{
    public const string Source = "https://learn.microsoft.com/windows/win32/taskschd/task-scheduler-start-page";

    /// <summary>Toutes les tâches visibles par ce compte, sauf celles de Windows.</summary>
    public static List<ScheduledTask> Read() => With(service =>
    {
        var list = new List<ScheduledTask>();
        Visit(service.Child("GetFolder", @"\"));
        return list.OrderBy(t => t.Title ?? t.Path.TrimStart('\\'), StringComparer.CurrentCultureIgnoreCase).ToList();

        void Visit(ComObject folder)
        {
            foreach (var task in folder.Child("GetTasks", 1).Items()) // tâches masquées comprises
            {
                string? command = null, title = null;
                var definition = task.Child("Definition");
                foreach (var action in definition.Child("Actions").Items())
                {
                    if (action["Type"] is not 0 || command is not null) continue;
                    var file = action["Path"] as string ?? "";
                    command = $"{file} {action["Arguments"]}".Trim();
                    title = ProgramTitle.Of(Environment.ExpandEnvironmentVariables(file).Trim('"'));
                }
                var next = (DateTime)task["NextRunTime"]!;
                list.Add(new((string)task["Path"]!, task["Enabled"] is true, definition.Child("RegistrationInfo")["Author"] as string, command, next.Year > 2000 ? next : null, title));
            }
            foreach (var child in folder.Child("GetFolders", 0).Items())
                if (!IsWindows((string)child["Path"]! + @"\")) Visit(child);
        }
    });

    internal static bool IsWindows(string path) => path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase);

    internal static T With<T>(Func<ComObject, T> action)
    {
        try
        {
            using var service = ComObject.Create(new Guid("0F87369F-A4E5-4CFC-BD3E-73E6154572DD"));
            service.Call("Connect");
            return action(service);
        }
        // Un fichier absent ou un accès refusé arrive sous sa forme .NET habituelle, déjà prise en charge par le moteur.
        catch (COMException e) { throw new SafetyException(string.Format(Messages.SchedulerRefused, e.Message.Trim())); }
    }
}

/// <summary>Active ou désactive une tâche. Celles de Windows sont toujours refusées.</summary>
internal sealed class TaskHandler : IActionHandler
{
    public ActionKind Kind => ActionKind.SetTaskEnabled;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        var wanted = Wanted(request);
        return Read(request.Target) == wanted ? throw new SafetyException(Messages.AlreadyDone) : new((!wanted).ToString(), 0);
    }

    public string? Prepare(string id, ActionRequest request) => null;

    public void Execute(JournalEntry entry) => Write(entry.Request.Target, Wanted(entry.Request));

    public void Undo(JournalEntry entry) => Write(entry.Request.Target, !Wanted(entry.Request));

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry) =>
        Read(entry.Request.Target) == Wanted(entry.Request) ? ActualState.After : ActualState.Before;

    private static bool Wanted(ActionRequest request) =>
        bool.TryParse(request.Argument, out var enabled) ? enabled : throw new SafetyException(Messages.StateInvalid);

    private static bool Read(string path) => WithTask(path, task => task["Enabled"] is true);

    private static void Write(string path, bool enabled) => WithTask(path, task =>
    {
        task["Enabled"] = enabled;
        return true;
    });

    private static T WithTask<T>(string path, Func<ComObject, T> action)
    {
        if (!path.StartsWith('\\') || path.Contains("..") || path.Contains('/') || ScheduledTasks.IsWindows(path))
            throw new SafetyException(string.Format(Messages.TaskOfWindows, path));
        return ScheduledTasks.With(service => action(service.Child("GetFolder", @"\").Child("GetTask", path)));
    }
}

public enum ScanFrequency { Daily, Weekly }

/// <summary>Analyse planifiée d'AxoLot, sans droits admin. Elle ne fait que lire puis prévenir.</summary>
public sealed class ScanScheduleHandler : IActionHandler
{
    public const string Target = @"\AxoLot - analyse", Flag = "--analyse";

    public ActionKind Kind => ActionKind.SetScanSchedule;
    public Reversibility Reversibility => Reversibility.Full;

    public static ScanFrequency? Current() => Frequency(Xml());

    public Snapshot Capture(ActionRequest request)
    {
        if (request.Target != Target) throw new SafetyException(Messages.TaskForbidden);
        var xml = Xml();
        return Frequency(xml) == Wanted(request) ? throw new SafetyException(Messages.AlreadyDone) : new(xml, 0);
    }

    public string? Prepare(string id, ActionRequest request) => null;

    public void Execute(JournalEntry entry) => Write(Wanted(entry.Request) is { } frequency ? Build(frequency) : "");

    public void Undo(JournalEntry entry) => Write(entry.Before);

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry)
    {
        var current = Frequency(Xml());
        return current == Wanted(entry.Request) ? ActualState.After : current == Frequency(entry.Before) ? ActualState.Before : ActualState.Unknown;
    }

    private static ScanFrequency? Wanted(ActionRequest request) => request.Argument is null ? null
        : Enum.TryParse<ScanFrequency>(request.Argument, out var value) && Enum.IsDefined(value) ? value : throw new SafetyException(Messages.FrequencyInvalid);

    private static ScanFrequency? Frequency(string xml) =>
        xml.Length == 0 ? null : xml.Contains("<ScheduleByWeek>", StringComparison.Ordinal) ? ScanFrequency.Weekly : ScanFrequency.Daily;

    private static string Xml() => ScheduledTasks.With(service =>
    {
        foreach (var task in service.Child("GetFolder", @"\").Child("GetTasks", 1).Items())
            if (task["Path"] is Target) return (string)task["Xml"]!;
        return "";
    });

    private static void Write(string xml) => ScheduledTasks.With(service =>
    {
        var folder = service.Child("GetFolder", @"\");
        if (xml.Length == 0) folder.Call("DeleteTask", Target[1..], 0);
        else folder.Call("RegisterTask", Target[1..], xml, 6, null, null, 3); // créer ou remplacer, session de l'utilisateur
        return true;
    });

    /// <summary>À midi, ou dès que possible si le PC était éteint. Jamais sur batterie, jamais en administrateur.</summary>
    private static string Build(ScanFrequency frequency)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var schedule = frequency == ScanFrequency.Daily
            ? "<ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>"
            : "<ScheduleByWeek><WeeksInterval>1</WeeksInterval><DaysOfWeek><Monday /></DaysOfWeek></ScheduleByWeek>";
        return $"""
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Author>AxoLot</Author><Description>Analyse en lecture seule, sans aucune modification du PC.</Description></RegistrationInfo>
              <Triggers><CalendarTrigger><StartBoundary>{DateTime.Today:yyyy-MM-dd}T12:00:00</StartBoundary>{schedule}</CalendarTrigger></Triggers>
              <Principals><Principal id="Author"><UserId>{identity.User!.Value}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
              <Settings><StartWhenAvailable>true</StartWhenAvailable><ExecutionTimeLimit>PT12H</ExecutionTimeLimit><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy></Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(Environment.ProcessPath!)}</Command><Arguments>{Flag}</Arguments></Exec></Actions>
            </Task>
            """;
    }
}
