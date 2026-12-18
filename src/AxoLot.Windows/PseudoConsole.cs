using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Windows;

/// <summary>
/// Lance un outil dans une console invisible : certains, dont winget, ne donnent leur avancement que s'ils se croient devant un écran.
/// https://learn.microsoft.com/windows/console/creating-a-pseudoconsole-session
/// </summary>
internal static class PseudoConsole
{
    private const int StartupInfoSize = 112, UseStdHandles = 0x100;

    /// <param name="arguments">Sans espace ni guillemet : contrôlés par l'appelant.</param>
    /// <param name="output">Texte brut, codes de couleur et de position compris.</param>
    /// <returns>Code de sortie.</returns>
    public static int Run(string file, IEnumerable<string> arguments, Action<string> output)
    {
        if (arguments.Any(a => a.Length == 0 || a.AsSpan().IndexOfAny(" \t\"") >= 0)) throw new ArgumentException("Argument à protéger.", nameof(arguments));
        Check(CreatePipe(out var inputRead, out var inputWrite, 0, 0));
        Check(CreatePipe(out var outputRead, out var outputWrite, 0, 0));
        using var stdin = inputWrite;
        using var reader = new StreamReader(new FileStream(outputRead, FileAccess.Read), Encoding.UTF8);
        nint console;
        using (inputRead)
        using (outputWrite)
        {
            // Large : une ligne d'avancement ne doit pas être coupée.
            if (CreatePseudoConsole(200 | 50 << 16, inputRead, outputWrite, 0, out console) is var code and not 0) throw new Win32Exception(code);
        }

        var reading = Task.Run(() =>
        {
            var buffer = new char[4096];
            while (reader.Read(buffer, 0, buffer.Length) is > 0 and var count) output(new(buffer, 0, count));
        });
        try
        {
            using var process = Start($"\"{file}\" {string.Join(' ', arguments)}", console);
            _ = WaitForSingleObject(process, uint.MaxValue); // pas d'arrêt forcé : interrompre une installation serait pire
            Check(GetExitCodeProcess(process, out var code));
            return code;
        }
        finally
        {
            ClosePseudoConsole(console); // termine aussi la lecture
            reading.Wait();
        }
    }

    private static SafeProcessHandle Start(string commandLine, nint console)
    {
        nint size = 0;
        InitializeProcThreadAttributeList(0, 1, 0, ref size);
        var attributes = Marshal.AllocHGlobal(size);
        var startup = Marshal.AllocHGlobal(StartupInfoSize);
        try
        {
            Check(InitializeProcThreadAttributeList(attributes, 1, 0, ref size));
            const nint pseudoConsole = 0x20016;
            Check(UpdateProcThreadAttribute(attributes, 0, pseudoConsole, console, nint.Size, 0, 0));
            // STARTUPINFOEX 64 bits : taille, indicateurs, puis la liste d'attributs à la fin.
            for (var i = 0; i < StartupInfoSize; i++) Marshal.WriteByte(startup, i, 0);
            Marshal.WriteInt32(startup, 0, StartupInfoSize);
            Marshal.WriteInt32(startup, 60, UseStdHandles); // sinon l'outil garderait les sorties de ce processus
            Marshal.WriteIntPtr(startup, StartupInfoSize - nint.Size, attributes);
            const uint extendedStartup = 0x80000;
            Check(CreateProcessW(null, new StringBuilder(commandLine), 0, 0, false, extendedStartup, 0, null, startup, out var created));
            CloseHandle(created.Thread);
            return new(created.Process, ownsHandle: true);
        }
        finally
        {
            DeleteProcThreadAttributeList(attributes);
            Marshal.FreeHGlobal(attributes);
            Marshal.FreeHGlobal(startup);
        }
    }

    private static void Check(bool success)
    {
        if (!success) throw new Win32Exception();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, nint security, int size);

    [DllImport("kernel32")]
    private static extern int CreatePseudoConsole(int size, SafeFileHandle input, SafeFileHandle output, uint flags, out nint console);

    [DllImport("kernel32")]
    private static extern void ClosePseudoConsole(nint console);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(nint list, int count, int flags, ref nint size);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(nint list, uint flags, nint attribute, nint value, nint size, nint previous, nint returned);

    [DllImport("kernel32")]
    private static extern void DeleteProcThreadAttributeList(nint list);

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string? application, StringBuilder commandLine, nint process, nint thread, bool inherit, uint flags,
        nint environment, string? directory, nint startup, out ProcessInformation created);

    [DllImport("kernel32", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GetExitCodeProcess(SafeProcessHandle process, out int code);

    [DllImport("kernel32")]
    private static extern bool CloseHandle(nint handle);
}
