using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

/// <summary>
/// Change un réglage d'alimentation de la liste fermée <see cref="PowerSetting"/>, dans les bornes de Microsoft.
/// Le journal garde les valeurs elles-mêmes : l'ancien plan peut disparaître.
/// </summary>
/// <param name="read">Remplacée, comme <paramref name="write"/>, par les tests.</param>
/// <param name="admin">Processus élevé : le freinage en arrière-plan, et rien d'autre. Sinon : tout sauf lui.</param>
internal sealed class PowerHandler(Func<PowerTarget, string?> read, Action<PowerTarget, string> write, bool admin = false) : IActionHandler
{
    public PowerHandler(bool admin = false) : this(PowerReader.Current, PowerWriter.Write, admin) { }

    public ActionKind Kind => ActionKind.SetPowerSetting;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        var target = Parse(request.Target);
        if (!target.Accepts(request.Argument)) throw new SafetyException(Messages.PowerOutOfRange);
        // Une valeur que Windows ne laisserait pas remettre rendrait l'annulation impossible.
        if (read(target) is not { } current || !target.Accepts(current)) throw new SafetyException(Messages.PowerUnreadable);
        if (current.Split('/').Length != request.Argument!.Split('/').Length) throw new SafetyException(Messages.PowerOutOfRange);
        return current == request.Argument ? throw new SafetyException(Messages.AlreadyDone) : new(current, 0);
    }

    public string? Prepare(string id, ActionRequest request) => null; // la valeur exacte est dans le journal

    public void Execute(JournalEntry entry) => write(Parse(entry.Request.Target), entry.Request.Argument!);

    public void Undo(JournalEntry entry)
    {
        if (Inspect(entry) != ActualState.After) throw new SafetyException(Messages.ValueChanged);
        write(Parse(entry.Request.Target), entry.Before);
    }

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry)
    {
        var current = read(Parse(entry.Request.Target));
        return current == entry.Request.Argument ? ActualState.After : current == entry.Before ? ActualState.Before : ActualState.Unknown;
    }

    private PowerTarget Parse(string target) =>
        PowerTarget.Parse(target) is { } parsed && parsed.Setting == PowerSetting.Throttling == admin ? parsed : throw new SafetyException(Messages.TargetForbidden);
}

/// <summary>Écriture d'un réglage. Appelée uniquement par <see cref="PowerHandler"/>, donc par le moteur de sécurité.</summary>
internal static class PowerWriter
{
    public static void Write(PowerTarget target, string value)
    {
        if (target.Setting == PowerSetting.Throttling)
        {
            using (var key = Registry.LocalMachine.CreateSubKey(PowerReader.Throttling))
            {
                if (value != PowerTarget.NotSet) key.SetValue(PowerReader.ThrottlingOff, int.Parse(value, CultureInfo.InvariantCulture), RegistryValueKind.DWord);
                else key.DeleteValue(PowerReader.ThrottlingOff, throwOnMissingValue: false);
                if (key.ValueCount + key.SubKeyCount > 0) return;
            }
            Registry.LocalMachine.DeleteSubKey(PowerReader.Throttling, throwOnMissingSubKey: false); // Windows n'a pas cette clé d'origine
            return;
        }
        if (target.Plan is not { } plan)
        {
            var mode = PowerReader.Modes.First(m => m.Value == Enum.Parse<PowerMode>(value)).Key;
            try { Check(target.Battery ? PowerSetUserConfiguredDCPowerMode(mode) : PowerSetUserConfiguredACPowerMode(mode)); }
            catch (EntryPointNotFoundException) { throw new SafetyException(Messages.PowerUnreadable); } // avant Windows 11
            return;
        }
        var before = PowerTarget.Numbers(PowerReader.Current(target)) ?? throw new SafetyException(Messages.PowerUnreadable);
        try
        {
            Write(plan, target, PowerTarget.Numbers(value)!);
            // Une valeur du plan actif ne s'applique qu'une fois ce plan activé : https://learn.microsoft.com/windows/win32/api/powersetting/nf-powersetting-powerwriteacvalueindex
            if (PowerReader.ActivePlan() == plan) Check(PowerSetActiveScheme(0, plan));
        }
        catch (Win32Exception)
        {
            Write(plan, target, before); // jamais une sorte de cœurs réglée et l'autre non
            throw;
        }
    }

    private static void Write(Guid plan, PowerTarget target, int[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            var id = PowerReader.SettingId(target.Setting, i);
            Check(target.Battery ? PowerWriteDCValueIndex(0, plan, PowerReader.Processor, id, (uint)values[i]) : PowerWriteACValueIndex(0, plan, PowerReader.Processor, id, (uint)values[i]));
        }
    }

    private static void Check(uint code)
    {
        if (code != 0) throw new Win32Exception((int)code);
    }

    /// <summary>https://learn.microsoft.com/windows/win32/api/powrprof/nf-powrprof-powersetuserconfiguredacpowermode</summary>
    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerSetUserConfiguredACPowerMode(in Guid mode);

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerSetUserConfiguredDCPowerMode(in Guid mode);

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerSetActiveScheme(nint root, in Guid scheme);

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerWriteACValueIndex(nint root, in Guid scheme, in Guid group, in Guid setting, uint value);

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerWriteDCValueIndex(nint root, in Guid scheme, in Guid group, in Guid setting, uint value);
}
