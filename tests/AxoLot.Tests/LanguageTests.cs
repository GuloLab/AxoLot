using System.Collections;
using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AxoLot.Core;
using AxoLot.UI;
using Xunit;

namespace AxoLot.Tests;

public partial class LanguageTests
{
    /// <summary>Les autres tests comparent des textes français, quelle que soit la langue du PC.</summary>
    [ModuleInitializer]
    internal static void French() => Language.Use("fr");

    public static TheoryData<string> Resources => ["Strings", "Messages"];

    private static Dictionary<string, string> Texts(string name, string code)
    {
        var manager = name == "Strings" ? Strings.ResourceManager : Messages.ResourceManager;
        var set = manager.GetResourceSet(code == "fr" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(code), true, false)!;
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    /// <summary>Aucun texte ne garde « PC » sous macOS, et la classe générée accepte toujours le remplacement.</summary>
    [Theory, InlineData("fr"), InlineData("en")]
    public void Every_text_says_Mac_on_macOS(string code)
    {
        var mac = new MacWording();
        Assert.All(Texts("Strings", code), t => Assert.DoesNotMatch(@"\bPCs?\b", mac.GetString(t.Key, CultureInfo.GetCultureInfo(code))));
        Assert.Equal(code == "fr" ? "L’état de ton Mac" : "Your Mac’s condition", mac.GetString("HomeTitle", CultureInfo.GetCultureInfo(code)));
        var field = typeof(Strings).GetField("resourceMan", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.Equal(typeof(ResourceManager), field?.FieldType);
    }

    [Theory, MemberData(nameof(Resources))]
    public void Every_text_exists_in_both_languages_with_the_same_values(string name)
    {
        var (french, english) = (Texts(name, "fr"), Texts(name, "en"));
        Assert.Equal(": ", english.GetValueOrDefault("Colon", ": "));
        Assert.Equal(french.Keys.Order(), english.Keys.Order());
        object[] values = [.. Enumerable.Range(0, 8).Select(_ => new FormatValue())];
        foreach (var (key, text) in french)
        {
            static string[] Places(string t) => [.. Place().Matches(t).Select(m => m.Value).Distinct().Order()];
            Assert.True(Places(text).SequenceEqual(Places(english[key])), key);
            Assert.Equal(text.Length == 0, english[key].Length == 0);
            if (Places(text).Length > 0) _ = string.Format(text, values) + string.Format(english[key], values);
            // « 1 élément(s) y sont » deviendrait « 1 élément y sont » : le verbe doit rester hors de la phrase.
            Assert.DoesNotMatch(@"\(s\)( [^ .,:;]+)? (sont|ont|seront|have|were|are)\b", text + english[key]);
            Assert.False(FrenchLeft().IsMatch(english[key]), $"{key} : {english[key]}");
            Assert.False(StraightQuote().IsMatch(text), $"{key} : {text}");
        }
    }

    /// <summary>Accepte tout format : seule la structure du texte est contrôlée.</summary>
    private sealed class FormatValue : IFormattable
    {
        public string ToString(string? format, IFormatProvider? provider) => "x";
    }

    [GeneratedRegex(@"\{\d")]
    private static partial Regex Place();

    [GeneratedRegex(@"[éèàêçùôî«»]| [:;?!]|\b(le|la|les|des|une|est|pas|avec)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FrenchLeft();

    [GeneratedRegex(@"\w'\w")]
    private static partial Regex StraightQuote();
}
