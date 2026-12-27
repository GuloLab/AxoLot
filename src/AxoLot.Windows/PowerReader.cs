using System.Runtime.InteropServices;
using System.Text;
using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

/// <summary>
/// Réglages d'alimentation qui s'appliquent vraiment. Lecture seule, sans droits admin.
/// Plans : https://learn.microsoft.com/windows/win32/api/powersetting/
/// Mode sous Windows 11 : https://learn.microsoft.com/windows/win32/api/powrprof/nf-powrprof-powergetuserconfiguredacpowermode
/// Aucune page de Microsoft trouvée pour le mode sous Windows 10, ni pour la liste des réglages qu'un mode remplace : lus dans le registre.
/// </summary>
public static class PowerReader
{
    private const string Root = @"SYSTEM\CurrentControlSet\Control\Power";

    /// <summary>Clé, nom et valeurs de la stratégie « PowerThrottlingTurnOff » : https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-power et PolicyDefinitions\Power.admx.</summary>
    internal const string Throttling = Root + @"\PowerThrottling", ThrottlingOff = "PowerThrottlingOff";

    internal static readonly Guid Processor = new("54533251-82be-4824-96c1-47b60b740d00");

    private static readonly Guid NoGroup = new("fea3413e-7e05-4911-9a71-700331f1c294"), Personality = new("245d8541-3943-4422-b025-13a784f679b7"),
        Typical = new("381b4222-f694-41f0-9685-ff5bb260df2e");

    private static readonly PowerSetting[] InPlan = [PowerSetting.Preference, PowerSetting.Minimum, PowerSetting.Maximum, PowerSetting.Boost];

    /// <summary>https://learn.microsoft.com/windows-hardware/customize/desktop/customize-power-slider</summary>
    internal static readonly Dictionary<Guid, PowerMode> Modes = new()
    {
        [new("961cc777-2547-4f9d-8174-7d86181b8a7a")] = PowerMode.Efficiency,
        [Guid.Empty] = PowerMode.Balanced,
        [new("3af9b8d9-7c97-431d-ad78-34a8bfea439f")] = PowerMode.BetterPerformance,
        [new("ded574b5-45a0-4f42-8737-46345c09c238")] = PowerMode.BestPerformance,
    };

    /// <returns>null si Windows ne donne pas son plan actif.</returns>
    public static PowerState? Read()
    {
        if (ActivePlan() is not { } plan) return null;
        var applies = Index(plan, NoGroup, Personality, battery: false) == 2; // 2 : type « Utilisation normale »
        var known = SensorReader.GetSystemPowerStatus(out var status);
        return new(Name(plan), applies, known && status.AcLine == 0, Side(plan, applies, battery: false),
            known && (status.BatteryFlag & 128) == 0 ? Side(plan, applies, battery: true) : null, // 128 : aucune batterie
            Number(Throttling, ThrottlingOff) == 1);
    }

    /// <summary>De quoi proposer des réglages. Plus long que <see cref="Read"/> : à l'ouverture d'un écran, pas à chaque relevé.</summary>
    public static PowerChoices? Choices()
    {
        if (ActivePlan() is not { } plan || Read() is not { } state) return null;
        PowerOptions Options(bool battery)
        {
            var modes = from mode in Modes
                        where mode.Key != Guid.Empty
                        from setting in InPlan
                        where Carries(mode.Key, SettingId(setting), battery)
                        select (Key: (mode.Value, setting), Values: Values(mode.Key, setting, battery));
            return new(Known(s => Values(plan, s, battery)), Known(s => Defaults(s, battery)),
                modes.Where(m => m.Values.Length > 0).ToDictionary(m => m.Key, m => m.Values),
                Configured(battery) is { } id && new PowerTarget(PowerSetting.Mode, battery, null).Accepts(ModeOf(id).ToString()));
        }
        static Dictionary<PowerSetting, int[]> Known(Func<PowerSetting, int[]> read) =>
            InPlan.Select(s => (Setting: s, Values: read(s))).Where(v => v.Values.Length > 0).ToDictionary(v => v.Setting, v => v.Values);
        return new(plan, state, Options(battery: false), state.Battery is null ? null : Options(battery: true));
    }

    /// <summary>Valeur en cours d'une cible, sous la forme du journal. null si Windows ne la donne pas.</summary>
    internal static string? Current(PowerTarget target)
    {
        if (target.Setting == PowerSetting.Throttling)
        {
            using var key = Registry.LocalMachine.OpenSubKey(Throttling);
            return key?.GetValue(ThrottlingOff) switch { null => PowerTarget.NotSet, 0 => "0", 1 => PowerTarget.TurnedOff, _ => null }; // autre contenu : AxoLot ne saurait pas le remettre
        }
        if (target.Plan is not { } plan) return Configured(target.Battery) is { } mode ? ModeOf(mode).ToString() : null;
        var values = Values(plan, target.Setting, target.Battery);
        return values.Length == Count(target.Setting) ? PowerTarget.Text(values) : null;
    }

    internal static Guid? ActivePlan()
    {
        if (PowerGetActiveScheme(0, out var pointer) != 0) return null;
        var plan = Marshal.PtrToStructure<Guid>(pointer);
        LocalFree(pointer);
        return plan;
    }

    private static PowerSide Side(Guid plan, bool applies, bool battery)
    {
        var overlay = Configured(battery) ?? FromRegistry(battery);
        PowerValue Value(PowerSetting setting)
        {
            var fromMode = applies && overlay is { } mode && Carries(mode, SettingId(setting), battery);
            return new(Values(fromMode ? overlay!.Value : plan, setting, battery), fromMode);
        }
        return new(ModeOf(overlay), Value(PowerSetting.Preference), Value(PowerSetting.Minimum), Value(PowerSetting.Maximum), Value(PowerSetting.Boost));
    }

    /// <returns>null avant Windows 11, qui a apporté cette fonction.</returns>
    private static Guid? Configured(bool battery)
    {
        try { return (battery ? PowerGetUserConfiguredDCPowerMode(out var mode) : PowerGetUserConfiguredACPowerMode(out mode)) == 0 ? mode : null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    private static Guid? FromRegistry(bool battery)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"{Root}\User\PowerSchemes");
        return Guid.TryParse(key?.GetValue(battery ? "ActiveOverlayDcPowerScheme" : "ActiveOverlayAcPowerScheme") as string, out var id) ? id : null;
    }

    private static PowerMode ModeOf(Guid? overlay) => overlay is not { } id ? PowerMode.Unknown : id == Typical ? PowerMode.Balanced : Modes.GetValueOrDefault(id);

    /// <summary>Interrogé sur un réglage que le mode ne fixe pas, Windows répond par une valeur d'usine, pas par celle du plan.</summary>
    private static bool Carries(Guid mode, Guid setting, bool battery)
    {
        var name = (battery ? "Dc" : "Ac") + "SettingIndex";
        var defaults = $@"{Root}\PowerSettings\{Processor}\{setting}\DefaultPowerSchemeValues\{mode}";
        return Number($@"{Root}\User\PowerSchemes\{mode}\{Processor}\{setting}", name) is not null || Number(defaults, name) is not null || Number(defaults, "Prov" + name) is not null;
    }

    private static int? Number(string path, string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey(path);
        return key?.GetValue(name) as int?;
    }

    private static Guid SettingId(PowerSetting setting) => setting switch
    {
        PowerSetting.Preference => new("36687f9e-e3a5-4dbf-b1dc-15eb381c6863"),
        PowerSetting.Minimum => new("893dee8e-2bef-41e0-89c6-b55d0929964c"),
        PowerSetting.Maximum => new("bc5038f7-23e0-4960-96da-33abaf5935ec"),
        PowerSetting.Boost => new("be337238-0d82-4146-a960-4f3749d470c7"),
        _ => throw new ArgumentOutOfRangeException(nameof(setting)),
    };

    /// <summary>PERFEPP, PERFEPP1 et PERFEPP2 se suivent, comme les variantes des autres réglages.</summary>
    internal static Guid SettingId(PowerSetting setting, int coreKind)
    {
        var bytes = SettingId(setting).ToByteArray();
        bytes[15] += (byte)coreKind;
        return new(bytes);
    }

    private static int[] Values(Guid scheme, PowerSetting setting, bool battery) => EachKind(setting, id => Index(scheme, Processor, id, battery));

    private static int[] Defaults(PowerSetting setting, bool battery) => EachKind(setting, id =>
        (battery ? PowerReadDCDefaultIndex(0, Typical, Processor, id, out var value) : PowerReadACDefaultIndex(0, Typical, Processor, id, out value)) == 0 ? (int)value : null);

    private static int[] EachKind(PowerSetting setting, Func<Guid, int?> read) => [.. Enumerable.Range(0, Count(setting)).Select(i => read(SettingId(setting, i))).OfType<int>()];

    private static int Count(PowerSetting setting) => setting == PowerSetting.Boost ? 1 : CoreKinds.Value;

    private static int? Index(Guid scheme, Guid group, Guid setting, bool battery) =>
        (battery ? PowerReadDCValueIndex(0, scheme, group, setting, out var value) : PowerReadACValueIndex(0, scheme, group, setting, out value)) == 0 ? (int)value : null;

    private static string Name(Guid plan)
    {
        var buffer = new byte[1024];
        var size = (uint)buffer.Length;
        return PowerReadFriendlyName(0, plan, 0, 0, buffer, ref size) == 0 ? Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0') : plan.ToString();
    }

    /// <summary>Sortes de cœurs du processeur : 1 pour un processeur classique, 2 avec des cœurs économes. Windows n'a de réglages que pour trois.</summary>
    private static readonly Lazy<int> CoreKinds = new(() =>
    {
        _ = GetSystemCpuSetInformation(null, 0, out var size, 0, 0);
        var sets = new byte[size];
        if (size == 0 || !GetSystemCpuSetInformation(sets, size, out size, 0, 0)) return 1;
        var highest = 0;
        // SYSTEM_CPU_SET_INFORMATION : taille de l'élément au début, EfficiencyClass à +18.
        for (var at = 0; at + 18 < size; at += Math.Max(32, BitConverter.ToInt32(sets, at))) highest = Math.Max(highest, sets[at + 18]);
        return Math.Clamp(highest + 1, 1, 3);
    });

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerGetActiveScheme(nint root, out nint scheme);

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerGetUserConfiguredACPowerMode(out Guid mode);

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerGetUserConfiguredDCPowerMode(out Guid mode);

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerReadACValueIndex(nint root, in Guid scheme, in Guid group, in Guid setting, out uint value);

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerReadDCValueIndex(nint root, in Guid scheme, in Guid group, in Guid setting, out uint value);

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerReadACDefaultIndex(nint root, in Guid personality, in Guid group, in Guid setting, out uint value);

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerReadDCDefaultIndex(nint root, in Guid personality, in Guid group, in Guid setting, out uint value);

    [DllImport("powrprof"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PowerReadFriendlyName(nint root, in Guid scheme, nint group, nint setting, [Out] byte[] name, ref uint size);

    [DllImport("kernel32")]
    private static extern nint LocalFree(nint memory);

    [DllImport("kernel32")]
    private static extern bool GetSystemCpuSetInformation([Out] byte[]? sets, int length, out int needed, nint process, uint flags);
}
