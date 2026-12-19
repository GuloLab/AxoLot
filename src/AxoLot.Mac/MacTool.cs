using System.Diagnostics;
using AxoLot.Core;

namespace AxoLot.Mac;

/// <summary>Outils fournis par macOS, appelés par leur chemin complet et sans interpréteur de commandes.</summary>
internal static class MacTool
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    public static (int Code, string Output, string Errors) Run(string path, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(path, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = "/" })!;
        var (output, errors) = (process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        if (!process.WaitForExit(Limit))
        {
            process.Kill(entireProcessTree: true);
            throw Failed(path, -1, "");
        }
        return (process.ExitCode, output.Result, errors.Result);
    }

    public static SafetyException Failed(string path, int code, string errors) => new(string.Format(Messages.ToolFailed, Path.GetFileName(path), code, errors.Trim()));
}
