using System.Diagnostics;

namespace AxoLot.Windows;

/// <summary>Nom lisible écrit par l'éditeur dans son fichier : « Microsoft Edge » plutôt que « MicrosoftEdgeAutoLaunch_0D25… ».</summary>
internal static class ProgramTitle
{
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + '\\';

    /// <summary>Null pour un outil de Windows : « rundll32 » ou « sc » ne disent pas quel programme les a appelés.</summary>
    public static string? Of(string? file)
    {
        if (file is null || file.StartsWith(Windows, StringComparison.OrdinalIgnoreCase)) return null;
        try { return FileVersionInfo.GetVersionInfo(file).FileDescription?.Trim() is { Length: > 0 } title ? title : null; }
        catch (IOException) { return null; }
    }
}
