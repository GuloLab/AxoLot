using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <summary>Noms et valeurs des capteurs dans la langue choisie.</summary>
public static partial class SensorText
{
    private static readonly ResourceManager Names = new("AxoLot.Pulse.SensorNames", typeof(SensorText).Assembly);

    /// <summary>« P-Core #3 » est cherché sous « P-Core #{0} ». Un nom inconnu reste tel que fourni par le matériel, en anglais.</summary>
    public static string Name(string name)
    {
        if (Language.Current != "fr") return name == "Memory" ? "Usage" : name; // « Memory » répéterait le titre de la carte
        var numbers = new List<object>();
        var key = Digits().Replace(name, m =>
        {
            numbers.Add(m.Value[1..]);
            return $"#{{{numbers.Count - 1}}}";
        });
        return Names.GetString(key) is { } text ? string.Format(text, [.. numbers]) : name;
    }

    /// <summary>Libellé dans une carte : la grandeur suffit, le composant est déjà nommé au-dessus.</summary>
    public static string Short(Reading reading) =>
        reading.Kind is HardwareKind.Cpu or HardwareKind.Gpu && Strings.ResourceManager.GetString("Unit" + reading.Unit) is { } text
            ? text : Name(reading.Name);

    public static string Value(SensorUnit unit, float? value) => value is not { } v ? Strings.Unavailable : unit switch
    {
        SensorUnit.Temperature => Format("{0:0} °C", v),
        SensorUnit.Load or SensorUnit.Level or SensorUnit.Control => Format("{0:0.#} %", v),
        SensorUnit.Clock => Format("{0:N0} MHz", v),
        SensorUnit.Voltage => Format("{0:0.000} V", v),
        SensorUnit.Current => Format("{0:0.00} A", v),
        SensorUnit.Power => Format("{0:0.0} W", v),
        SensorUnit.Fan => Format("{0:N0} {1}", v, Strings.SymFan),
        SensorUnit.Data => Format("{0:N1} {1}", v, Strings.SymGb),
        SensorUnit.SmallData => Format("{0:N0} {1}", v, Strings.SymMb),
        SensorUnit.Throughput => v < 1_000_000 ? Format("{0:N0} {1}/s", v / 1000, Strings.SymKb) : Format("{0:N1} {1}/s", v / 1_000_000, Strings.SymMb),
        SensorUnit.Energy => Format("{0:0.0} Wh", v / 1000),
        SensorUnit.Operations => Format("{0:N0} {1}", v, Strings.SymOps),
        SensorUnit.Milliseconds => Format("{0:0.00} ms", v),
        SensorUnit.LinkSpeed => Format("{0:0.#} GT/s", v),
        SensorUnit.Flag => v > 0 ? Strings.Yes : Strings.No,
        _ => Format("{0:N0}", v),
    };

    /// <summary>Unité brute, celle des valeurs exportées.</summary>
    public static string Symbol(SensorUnit unit) => unit switch
    {
        SensorUnit.Temperature => "°C",
        SensorUnit.Load or SensorUnit.Level or SensorUnit.Control => "%",
        SensorUnit.Clock => "MHz",
        SensorUnit.Voltage => "V",
        SensorUnit.Current => "A",
        SensorUnit.Power => "W",
        SensorUnit.Fan => Strings.SymFan,
        SensorUnit.Data => Strings.SymGb,
        SensorUnit.SmallData => Strings.SymMb,
        SensorUnit.Throughput => Strings.SymByte + "/s",
        SensorUnit.Energy => "mWh",
        SensorUnit.Operations => Strings.SymOps,
        SensorUnit.Milliseconds => "ms",
        SensorUnit.LinkSpeed => "GT/s",
        _ => "",
    };

    /// <summary>Titre d'une grandeur dans la page Capteurs.</summary>
    public static string Group(Reading reading) =>
        Strings.ResourceManager.GetString("Group" + (reading.Name == "PCIe Link Width" ? SensorUnit.LinkSpeed : reading.Unit))!;

    public static string Kind(HardwareKind kind) => Strings.ResourceManager.GetString("Kind" + kind)!;

    public static string Alert(PulseAlert alert) => string.Format(Strings.PulseAlertText,
        Name(alert.Reading.Hardware), Name(alert.Reading.Name), Value(alert.Reading.Unit, alert.Reading.Value), Threshold(alert), alert.Rule.Seconds);

    public static string Format(string format, params object[] values) => Plural.Format(format, values);

    /// <summary>Seuils d'une règle, l'un et l'autre pouvant manquer.</summary>
    public static string Threshold(AlertRule rule, SensorUnit unit) => string.Join(", ", new[]
    {
        rule.Above is { } above ? Format(Strings.PulseAbove, Value(unit, above)) : null,
        rule.Below is { } below ? Format(Strings.PulseBelow, Value(unit, below)) : null,
    }.OfType<string>());

    private static string Threshold(PulseAlert alert) =>
        alert.Reading.Value >= alert.Rule.Above
            ? Format(Strings.PulseAbove, Value(alert.Reading.Unit, alert.Rule.Above))
            : Format(Strings.PulseBelow, Value(alert.Reading.Unit, alert.Rule.Below));

    [GeneratedRegex(@"#\d+")]
    private static partial Regex Digits();
}
