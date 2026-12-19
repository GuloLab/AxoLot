using System.Text.RegularExpressions;

namespace AxoLot.Core;

/// <summary>« {0} fichier(s) » devient « 1 fichier » ou « 2 fichiers » : l'accord suit le dernier nombre écrit avant lui.</summary>
public static partial class Plural
{
    public static string Format(string format, params object[] values)
    {
        double? number = null;
        return string.Format(Marks().Replace(format, m =>
        {
            if (m.Groups[1].Success)
            {
                if (int.Parse(m.Groups[1].Value) is var i && i < values.Length && values[i] is int or long or float or double or decimal) number = Convert.ToDouble(values[i]);
                return m.Value;
            }
            if (number is not { } n) return m.Value;
            // « 0 fichier » et « 1,5 point » en français, « 0 files » et « 1.5 points » en anglais.
            var one = Language.Current == "fr" ? Math.Abs(n) < 2 : Math.Abs(n) == 1;
            return m.Value[0] == 'y' ? one ? "y" : "ies" : one ? "" : m.Value[1..^1];
        }), values);
    }

    [GeneratedRegex(@"\{(\d+)[^}]*\}|y\(ies\)|\((?:s|x|es)\)")]
    private static partial Regex Marks();
}
