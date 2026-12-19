using System.Diagnostics;
using System.Runtime.InteropServices;
using AxoLot.Core;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Windows;

/// <summary>
/// Activité de chaque programme, lue dans les compteurs de performance de Windows : ils couvrent aussi les programmes du système, sans droits admin.
/// https://learn.microsoft.com/windows/win32/api/pdh/nf-pdh-pdhgetrawcounterarrayw
/// </summary>
public static class ProgramMeter
{
    private static readonly Lock Gate = new();
    private static readonly string[] Names = ["ID Process", "% Processor Time", "Working Set - Private", "IO Data Bytes/sec"];
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(10);
    private static readonly nint[] Counters = new nint[Names.Length];
    private static readonly Dictionary<string, string> Titles = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<(long Id, string Name), (long Processor, long Transfer, string Path)> _last = [];
    private static nint _query;
    private static long _time;

    /// <summary>Null s'il n'y a pas de lecture récente à laquelle comparer.</summary>
    public static IReadOnlyList<ProgramLoad>? Read()
    {
        lock (Gate)
        {
            if (_query == 0) Open();
            Check(PdhCollectQueryData(_query));
            var (before, time) = (_last, Stopwatch.GetTimestamp());
            var elapsed = Stopwatch.GetElapsedTime(_time, time);
            var values = Counters.Select(Values).ToArray();
            var found = new List<(string Path, string Name, double Processor, long Memory, double Transfer)>();
            (_last, _time) = ([], time);
            for (var i = 0; i < values[0].Length; i++)
            {
                var (name, id) = values[0][i];
                // 0 : processeur au repos, et total. Les quatre listes viennent du même relevé, donc dans le même ordre.
                if (id == 0 || values.Any(v => i >= v.Length || v[i].Name != name || v[i].Value < 0)) continue;
                var (processor, memory, transfer) = (values[1][i].Value, values[2][i].Value, values[3][i].Value);
                var known = before.TryGetValue((id, name), out var old) && processor >= old.Processor && transfer >= old.Transfer;
                var path = known ? old.Path : ImageOf(id);
                _last[(id, name)] = (processor, transfer, path);
                found.Add(known ? (path, name, (processor - old.Processor) / (double)elapsed.Ticks, memory, (transfer - old.Transfer) / elapsed.TotalSeconds) : (path, name, 0, memory, 0));
            }
            if (before.Count == 0 || elapsed > Stale) return null;
            return [.. found.GroupBy(p => p.Path.Length > 0 ? p.Path : p.Name, StringComparer.OrdinalIgnoreCase).Select(g => new ProgramLoad(Title(g.First().Path, g.First().Name), g.First().Name,
                g.Count(), 100 * g.Sum(p => p.Processor) / Environment.ProcessorCount, g.Sum(p => p.Memory), g.Sum(p => p.Transfer)))];
        }
    }

    private static void Open()
    {
        Check(PdhOpenQueryW(null, 0, out var query));
        try
        {
            for (var i = 0; i < Names.Length; i++) Check(PdhAddEnglishCounterW(query, $@"\Process(*)\{Names[i]}", 0, out Counters[i]));
        }
        catch { _ = PdhCloseQuery(query); throw; }
        _query = query;
    }

    /// <summary>Valeurs brutes : celles que Windows calcule confondent deux processus du même nom quand l'un se ferme.</summary>
    private static (string Name, long Value)[] Values(nint counter)
    {
        var size = 0;
        var code = PdhGetRawCounterArrayW(counter, ref size, out _, 0);
        if (code != MoreData) Check(code);
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Check(PdhGetRawCounterArrayW(counter, ref size, out var count, buffer));
            return [.. Enumerable.Range(0, count).Select(i => Marshal.PtrToStructure<RawItem>(buffer + i * Marshal.SizeOf<RawItem>()))
                .Select(r => (Marshal.PtrToStringUni(r.Name)!, r.Status is 0 or 1 ? r.First : -1))]; // 0 et 1 : donnée valable
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static string Title(string path, string name)
    {
        if (path.Length == 0) return name;
        if (Titles.TryGetValue(path, out var title)) return title;
        try { title = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim(); }
        catch (IOException) { }
        return Titles[path] = string.IsNullOrEmpty(title) ? name : title;
    }

    /// <summary>Vide pour un programme du système : Windows n'ouvre son processus qu'à un administrateur.</summary>
    private static string ImageOf(long id)
    {
        using var process = OpenProcess(QueryLimited, false, (uint)id);
        var size = 32768;
        var path = new char[size];
        return !process.IsInvalid && QueryFullProcessImageNameW(process, 0, path, ref size) ? new(path, 0, size) : "";
    }

    private static void Check(uint code)
    {
        if (code != 0) throw new SafetyException(string.Format(Messages.CountersUnavailable, $"0x{code:X8}"));
    }

    private const uint MoreData = 0x800007D2, QueryLimited = 0x1000;

    /// <summary>PDH_RAW_COUNTER_ITEM_W</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct RawItem
    {
        public nint Name;
        public uint Status, TimeLow, TimeHigh;
        public long First, Second;
        public uint Count;
    }

    [DllImport("pdh", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? source, nint user, out nint query);

    [DllImport("pdh", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);

    [DllImport("pdh")]
    private static extern uint PdhCollectQueryData(nint query);

    [DllImport("pdh")]
    private static extern uint PdhCloseQuery(nint query);

    [DllImport("pdh", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetRawCounterArrayW(nint counter, ref int size, out int count, nint items);

    [DllImport("kernel32", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint id);

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, [Out] char[] path, ref int size);
}
