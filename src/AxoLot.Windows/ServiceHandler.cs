using System.ComponentModel;
using System.Runtime.InteropServices;
using AxoLot.Core;

namespace AxoLot.Windows;

public enum ServiceStart { Automatic = 2, Manual = 3, Disabled = 4, AutomaticDelayed = 12 }

/// <summary>Change le type de démarrage d'un service. Ne démarre et n'arrête rien.</summary>
internal sealed class ServiceHandler : IActionHandler
{
    /// <summary>Services sans lesquels Windows, sa sécurité ou ses mises à jour ne fonctionnent plus.</summary>
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "SamSs", "Power", "PlugPlay", "ProfSvc", "UserManager",
        "BrokerInfrastructure", "SystemEventsBroker", "CoreMessagingRegistrar", "StateRepository", "AppXSvc",
        "EventLog", "EventSystem", "Schedule", "Winmgmt", "gpsvc", "CryptSvc", "KeyIso", "Dhcp", "Dnscache", "nsi", "NlaSvc",
        "WinDefend", "WdNisSvc", "MDCoreSvc", "Sense", "SecurityHealthService", "wscsvc", "webthreatdefsvc", "mpssvc", "BFE",
        "wuauserv", "UsoSvc", "WaaSMedicSvc", "BITS", "DoSvc", "TrustedInstaller", "msiserver", "VSS", "swprv", "Appinfo",
    };

    internal static bool IsProtected(string name) => Protected.Contains(name);

    public ActionKind Kind => ActionKind.SetServiceStartMode;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        if (IsProtected(request.Target))
            throw new SafetyException($"Service indispensable, jamais modifié : {request.Target}");
        var wanted = Parse(request.Argument);
        var current = Read(request.Target);
        if (current == wanted) throw new SafetyException("Déjà dans l'état demandé.");
        return new(current.ToString(), 0);
    }

    public string? Prepare(string id, ActionRequest request) => null;

    public void Execute(JournalEntry entry) => Write(entry.Request.Target, Parse(entry.Request.Argument));

    public void Undo(JournalEntry entry)
    {
        if (Inspect(entry) != ActualState.After)
            throw new SafetyException("Le service a été modifié depuis. Il est laissé tel quel.");
        Write(entry.Request.Target, Parse(entry.Before));
    }

    public void Purge(JournalEntry entry) => throw new SafetyException("Rien à purger.");

    public ActualState Inspect(JournalEntry entry)
    {
        var current = Read(entry.Request.Target);
        return current == Parse(entry.Request.Argument) ? ActualState.After
            : current == Parse(entry.Before) ? ActualState.Before
            : ActualState.Unknown;
    }

    private static ServiceStart Parse(string? text) =>
        Enum.TryParse<ServiceStart>(text, out var mode) && Enum.IsDefined(mode)
            ? mode
            : throw new SafetyException("Type de démarrage invalide.");

    internal static ServiceStart Read(string name) => With(name, 0x1, service =>
    {
        QueryServiceConfigW(service, 0, 0, out var size);
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!QueryServiceConfigW(service, buffer, size, out _)) throw new Win32Exception(Marshal.GetLastPInvokeError());
            // QUERY_SERVICE_CONFIG commence par le type de service puis le type de démarrage.
            if ((Marshal.ReadInt32(buffer) & 0x30) == 0) throw new SafetyException("Les pilotes ne sont pas modifiables ici.");
            var start = Marshal.ReadInt32(buffer, 4);
            if (start != 2) return (ServiceStart)start;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        if (!QueryServiceConfig2W(service, 3, out var delayed, sizeof(int), out _)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        return delayed != 0 ? ServiceStart.AutomaticDelayed : ServiceStart.Automatic;
    });

    private static void Write(string name, ServiceStart mode) => With(name, 0x3, service =>
    {
        const uint noChange = 0xFFFFFFFF;
        var start = mode == ServiceStart.AutomaticDelayed ? 2u : (uint)mode;
        if (!ChangeServiceConfigW(service, noChange, start, noChange, null, null, 0, null, null, null, null))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        if (start == 2)
        {
            var delayed = mode == ServiceStart.AutomaticDelayed ? 1 : 0;
            if (!ChangeServiceConfig2W(service, 3, ref delayed)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        return true;
    });

    private static T With<T>(string name, uint access, Func<nint, T> action)
    {
        var manager = OpenSCManagerW(null, null, 0x1);
        if (manager == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            var service = OpenServiceW(manager, name, access);
            if (service == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
            try { return action(service); }
            finally { CloseServiceHandle(service); }
        }
        finally
        {
            CloseServiceHandle(manager);
        }
    }

    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenSCManagerW(string? machine, string? database, uint access);

    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenServiceW(nint manager, string name, uint access);

    [DllImport("advapi32")]
    private static extern bool CloseServiceHandle(nint handle);

    [DllImport("advapi32", SetLastError = true)]
    private static extern bool QueryServiceConfigW(nint service, nint buffer, int size, out int needed);

    [DllImport("advapi32", SetLastError = true)]
    private static extern bool QueryServiceConfig2W(nint service, int level, out int delayed, int size, out int needed);

    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ChangeServiceConfigW(nint service, uint type, uint start, uint error, string? path, string? group,
        nint tag, string? dependencies, string? account, string? password, string? display);

    [DllImport("advapi32", SetLastError = true)]
    private static extern bool ChangeServiceConfig2W(nint service, int level, ref int delayed);
}
