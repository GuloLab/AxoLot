using System.Runtime.InteropServices;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <summary>Corbeille de l'utilisateur, tous disques réunis.</summary>
public static class RecycleBin
{
    public const string Target = "shell:RecycleBinFolder", Source = "https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shemptyrecyclebinw";

    public static BinContent Read()
    {
        var info = new Info { Size = Marshal.SizeOf<Info>() };
        var code = SHQueryRecycleBinW(null, ref info);
        if (code < 0) throw new SafetyException(string.Format(Messages.BinUnreadable, $"0x{code:X8}"));
        return new(info.Bytes, info.Items);
    }

    internal static void Empty()
    {
        var code = SHEmptyRecycleBinW(0, null, NoConfirmation | NoProgress | NoSound);
        if (code < 0) throw new SafetyException(string.Format(Messages.BinFailed, $"0x{code:X8}"));
    }

    private const uint NoConfirmation = 1, NoProgress = 2, NoSound = 4;

    /// <summary>SHQUERYRBINFO</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public int Size;
        public long Bytes, Items;
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? root, ref Info info);

    [DllImport("shell32", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(nint window, string? root, uint flags);
}

/// <summary>Vide la corbeille. Refusé si son contenu a changé depuis l'aperçu montré à l'utilisateur.</summary>
internal sealed class RecycleBinHandler(Func<BinContent> read, Action empty) : IActionHandler
{
    public RecycleBinHandler() : this(RecycleBin.Read, RecycleBin.Empty) { }

    public ActionKind Kind => ActionKind.EmptyRecycleBin;
    public Reversibility Reversibility => Reversibility.None;

    public Snapshot Capture(ActionRequest request)
    {
        if (request.Target != RecycleBin.Target || request.Argument is not null) throw new SafetyException(Messages.ActionForbidden);
        var content = read();
        return content.Items == 0 ? throw new SafetyException(Messages.BinEmpty) : new(Describe(content), content.Size);
    }

    public string? Prepare(string id, ActionRequest request) => null; // une copie annulerait le gain de place ; l'aperçu le dit

    public void Execute(JournalEntry entry) => empty();

    public void Undo(JournalEntry entry) => throw new SafetyException(Messages.BinNoUndo);

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry) => read() is var now && now.Items == 0 ? ActualState.After
        : Describe(now) == entry.Before ? ActualState.Before : ActualState.Unknown;

    private static string Describe(BinContent content) => $"{content.Size}|{content.Items}";
}
