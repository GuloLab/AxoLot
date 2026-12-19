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
    public static string Format(string format, params object[] values) => Plural.Format(format, values);

    public static string Get(string key) => Strings.ResourceManager.GetString(key) ?? key;

    /// <summary>Texte propre au système s'il existe (clé suivie de « Linux » ou « Mac »), sinon le texte commun.</summary>
    public static string Os(string key) => (OperatingSystem.IsWindows() ? null : Strings.ResourceManager.GetString(key + (OperatingSystem.IsMacOS() ? "Mac" : "Linux"))) ?? Get(key);

    public static string Size(long bytes) => bytes switch
    {
        < 1024 => Format(Strings.Bytes, bytes),
        < 1024 * 1024 => Format("{0:0.#} {1}", bytes / 1024d, Strings.SymKb),
        < 1024L * 1024 * 1024 => Format("{0:0.#} {1}", bytes / 1048576d, Strings.SymMb),
        _ => Format("{0:0.##} {1}", bytes / 1073741824d, Strings.SymGb),
    };

    public static bool IsExpected(Exception e) =>
        e is SafetyException or IOException or UnauthorizedAccessException or System.Security.SecurityException or Win32Exception or SqliteException;

    public static string Report(IReadOnlyCollection<JournalEntry> results, int expected, ActionState success)
    {
        var ok = results.Count(r => r.State == success);
        return ok == expected ? Format(Strings.ResultOk, ok) : Format(Strings.ResultPartial, ok, expected - ok);
    }

    public static Task<bool> AskAsync(Visual view, string message, string? yes = null, string? no = null) =>
        TopLevel.GetTopLevel(view) is Window owner ? ConfirmDialog.AskAsync(owner, message, yes, no) : Task.FromResult(false);
}
