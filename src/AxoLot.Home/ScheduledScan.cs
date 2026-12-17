using System.Diagnostics;
using Avalonia.Controls;
using AxoLot.Care;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Home;

/// <summary>Analyse lancée par le Planificateur : lit, prévient s'il y a quelque chose à regarder, ne modifie rien.</summary>
public static class ScheduledScan
{
    public static bool TryRun(string[] args, out int exitCode)
    {
        exitCode = 0;
        if (args is not [ScanScheduleHandler.Flag]) return false;
        var issues = Find(Checks.All);
        if (issues.Count == 0) return true;
        var text = CareText.Format(Strings.ScanFound, issues.Count) + string.Concat(issues.Take(4).Select(c => "\n• " + c.Title));
        exitCode = AxoApp.RunNotice("AxoLot", () =>
        {
            var open = new Button { Content = Strings.ScanOpen, Classes = { "accent" } };
            open.Click += (_, _) => Process.Start(Environment.ProcessPath!)?.Dispose();
            return new NoticeWindow("AxoLot", Strings.ScanTitle, text, null, open);
        });
        return true;
    }

    /// <summary>Un contrôle en défaut est ignoré : prévenir sans preuve inquiéterait pour rien.</summary>
    internal static List<Check> Find(IEnumerable<(string Name, Func<IEnumerable<Check>> Run)> checks) => [.. checks.SelectMany(c =>
    {
        try { return c.Run().ToArray(); }
        catch (Exception e) when (e is not OutOfMemoryException) { return []; }
    }).Where(c => c.State < CheckState.Unavailable).OrderBy(c => c.State)];
}
