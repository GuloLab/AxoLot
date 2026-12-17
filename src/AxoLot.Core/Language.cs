using System.Globalization;

namespace AxoLot.Core;

/// <summary>Français ou anglais, pour tout le processus. À choisir avant le premier texte affiché.</summary>
public static class Language
{
    /// <summary>Formats régionaux de Windows, relevés avant tout changement : encodage des outils système et tableurs.</summary>
    public static CultureInfo Region { get; } = CultureInfo.CurrentCulture;

    private static readonly string Windows = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en";

    private static string Setting => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxoLot", "language");

    public static string Current => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    /// <summary>« fr » ou « en », ou null pour suivre Windows. Appliqué à la prochaine ouverture.</summary>
    public static string? Choice
    {
        get
        {
            try { return File.ReadAllText(Setting).Trim() switch { "fr" => "fr", "en" => "en", _ => null }; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        }
        set
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Setting)!);
            File.WriteAllText(Setting, value ?? "");
        }
    }

    /// <param name="code">Imposé au processus élevé par l'interface, sinon le réglage.</param>
    public static void Use(string? code = null)
    {
        code ??= Choice ?? Windows;
        var formats = Region.TwoLetterISOLanguageName == code ? Region : CultureInfo.GetCultureInfo(code == "fr" ? "fr-FR" : "en-US");
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = formats;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
    }
}
