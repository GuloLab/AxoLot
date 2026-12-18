using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AxoLot.Windows;

/// <summary>
/// Fenêtre jamais affichée du processus admin : sans elle, l'installateur et l'arrêt de Windows ne peuvent pas lui demander
/// de se fermer, et une mise à jour échoue. Elle accepte, sauf pendant une action.
/// </summary>
internal static class ClosingWindow
{
    private const uint QueryEndSession = 0x11, EndSession = 0x16;

    private static readonly WindowProc Handler = Handle; // gardé : Windows appelle ce délégué pendant toute la vie du processus
    private static int _busy;

    /// <summary>Refuse la fermeture jusqu'à Dispose.</summary>
    public static IDisposable Busy() => new BusyScope();

    public static void Start()
    {
        var thread = new Thread(Run) { IsBackground = true, Name = "fermeture" };
        thread.Start();
    }

    internal static nint Handle(nint window, uint message, nint w, nint l)
    {
        if (message == QueryEndSession) return Volatile.Read(ref _busy) == 0 ? 1 : 0;
        if (message == EndSession && w != 0) Environment.Exit(0);
        return DefWindowProcW(window, message, w, l);
    }

    private static void Run()
    {
        var type = new WindowClass { Procedure = Marshal.GetFunctionPointerForDelegate(Handler), Instance = GetModuleHandleW(null), Name = "AxoLot.Fermeture" };
        if (RegisterClassW(type) == 0 || CreateWindowExW(0, type.Name, "AxoLot", 0, 0, 0, 0, 0, 0, 0, type.Instance, 0) == 0)
            throw new Win32Exception();
        while (GetMessageW(out var message, 0, 0, 0) > 0) DispatchMessageW(message);
    }

    private sealed class BusyScope : IDisposable
    {
        public BusyScope() => Interlocked.Increment(ref _busy);
        public void Dispose() => Interlocked.Decrement(ref _busy);
    }

    private delegate nint WindowProc(nint window, uint message, nint w, nint l);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class WindowClass
    {
        public uint Style;
        public nint Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public string? Menu;
        public string Name = "";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint W, L;
        public uint Time;
        public int X, Y;
    }

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassW(WindowClass type);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint extended, string type, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);
    [DllImport("user32")] private static extern nint DefWindowProcW(nint window, uint message, nint w, nint l);
    [DllImport("user32")] private static extern int GetMessageW(out Message message, nint window, uint first, uint last);
    [DllImport("user32")] private static extern nint DispatchMessageW(in Message message);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
}
