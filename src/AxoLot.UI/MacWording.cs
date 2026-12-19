using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;

namespace AxoLot.UI;

/// <summary>Sous macOS, les textes disent « Mac » et non « PC ». Les deux mots s'accordent pareil : un remplacement évite de doubler chaque texte.</summary>
public sealed partial class MacWording() : ResourceManager("AxoLot.UI.Strings", typeof(Strings).Assembly)
{
    /// <summary>À appeler avant de lire un texte. Le champ est celui de la classe générée, qui n'offre pas d'autre accès ; un test le surveille.</summary>
    public static void Use() => typeof(Strings).GetField("resourceMan", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, new MacWording());

    public override string? GetString(string name, CultureInfo? culture) =>
        base.GetString(name, culture) is { } text ? Pc().Replace(text, "Mac") : null;

    [GeneratedRegex(@"\bPC(?=s?\b)")]
    private static partial Regex Pc();
}
