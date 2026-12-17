using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using Microsoft.Data.Sqlite;

namespace AxoLot.Care;

/// <summary>Textes et petits gestes communs aux écrans de maintenance.</summary>
public static class CareText
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    public static string Format(string format, params object[] values) => string.Format(French, format, values);

    public static string Get(string key) => Strings.ResourceManager.GetString(key, French) ?? key;

    public static string Size(long bytes) => bytes switch
    {
        < 1024 => Format(Strings.Bytes, bytes),
        < 1024 * 1024 => Format("{0:0.#} Ko", bytes / 1024d),
        < 1024L * 1024 * 1024 => Format("{0:0.#} Mo", bytes / 1048576d),
        _ => Format("{0:0.##} Go", bytes / 1073741824d),
    };

    public static bool IsExpected(Exception e) =>
        e is SafetyException or IOException or UnauthorizedAccessException or System.Security.SecurityException or Win32Exception or SqliteException;

    public static string Report(IReadOnlyCollection<JournalEntry> results, int expected, ActionState success)
    {
        var ok = results.Count(r => r.State == success);
        return ok == expected ? Format(Strings.ResultOk, ok) : Format(Strings.ResultPartial, ok, expected - ok);
    }

    public static Task<bool> AskAsync(Visual view, string message) =>
        TopLevel.GetTopLevel(view) is Window owner ? ConfirmDialog.AskAsync(owner, message) : Task.FromResult(false);
}
