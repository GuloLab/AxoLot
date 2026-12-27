using System.Xml.Linq;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.Windows;
using AxoLot.UI;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Historiques simulés : le vrai PC n'a pas encore 60 jours de relevés.</summary>
public sealed class WearTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static List<WearPoint> Daily(int days, Func<int, double> value) =>
        [.. Enumerable.Range(0, days).Select(d => new WearPoint(Start.AddDays(d), value(d)))];

    [Fact]
    public void Tendance_seulement_apres_60_jours_et_4_releves()
    {
        Assert.Null(Wear.Trend(Daily(59, d => d)));
        Assert.Null(Wear.Trend([new(Start, 1), new(Start.AddDays(30), 2), new(Start.AddDays(90), 3)]));
        Assert.Equal(Start.AddDays(60), Wear.ReadyOn(Daily(10, d => d), Start.AddDays(10)));
        Assert.Equal(Start.AddDays(60), Wear.ReadyOn([], Start));
    }

    [Fact]
    public void Pente_par_an_sur_un_historique_simule()
    {
        // Batterie qui perd 6 points par an, mesurée chaque semaine pendant six mois, avec du bruit.
        var points = Enumerable.Range(0, 26).Select(w => new WearPoint(Start.AddDays(w * 7), 100 - 6.0 * w * 7 / 365.25 + (w % 2 == 0 ? 0.3 : -0.3))).ToList();
        var trend = Wear.Trend(points)!;
        Assert.InRange(trend.PerYear, -6.3, -5.7);
        Assert.Equal(26, trend.Count);
        Assert.Equal(Start, trend.From);

        Assert.Equal(0, Wear.Trend(Daily(90, _ => 3))!.PerYear); // usure par pas de 1 % : rien de mesurable
    }

    [Fact]
    public void Refroidissement_compare_le_premier_et_le_dernier_mois_a_charge_egale()
    {
        var now = Start.AddDays(80);
        var temperature = new List<SeriesPoint>();
        var load = new List<SeriesPoint>();
        for (var day = 0; day <= 80; day++)
            for (var m = 0; m < 20; m++)
            {
                var time = Start.AddDays(day).AddMinutes(m);
                var busy = m % 2 == 0;
                load.Add(new(time, 0, busy ? 45 : 5, 0));
                temperature.Add(new(time, 0, (busy ? 70 : 40) + day * 0.05f, 0)); // +4 °C en 80 jours
            }

        Assert.Null(Wear.Cooling(temperature, load, Start.AddDays(59)));
        var result = Wear.Cooling(temperature, load, now)!;
        var busyBand = result.Single(r => r.Load == (30, 60)).Result;
        Assert.InRange(busyBand.After!.Value - busyBand.Before!.Value, 2.5, 4);
        Assert.DoesNotContain(result, r => r.Load == (60, 101)); // aucune minute dans cette tranche
    }

    [Fact]
    public void Journal_d_usure_un_releve_par_jour()
    {
        var folder = Path.Combine(Path.GetTempPath(), "AxoLot.Tests", Guid.NewGuid().ToString("N"));
        WindowsSafety.UseWindowsSqlite();
        try
        {
            using (var log = new WearLog(folder))
            {
                log.Record(Start, "ssd:x:used", 1);
                log.Record(Start.AddHours(2), "ssd:x:used", 2); // même jour : remplace
                log.Record(Start.AddDays(1), "ssd:x:used", 3);
                log.Record(Start.AddDays(1), "autre", double.NaN);
            }
            using var reopened = new WearLog(folder);
            Assert.Equal([2.0, 3.0], reopened.Read("ssd:x:used").Select(p => p.Value));
            Assert.Empty(reopened.Read("autre"));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Journal_de_sante_NVMe_lu_selon_la_norme()
    {
        var log = new byte[512];
        (log[0], log[3], log[4], log[5]) = (0, 97, 10, 4);
        BitConverter.GetBytes(12_678_000UL).CopyTo(log, 48); // unités de 512 000 octets
        BitConverter.GetBytes(422UL).CopyTo(log, 128);
        BitConverter.GetBytes(2UL).CopyTo(log, 160);

        var s = SsdHealth.Parse(log, "SAMSUNG", "S1");
        Assert.Equal((0, 4, 97, 10, 422L, 2L), (s.Critical, s.Used, s.Spare, s.SpareThreshold, s.Hours, s.MediaErrors));
        Assert.InRange(s.WrittenTb, 6.49, 6.5);
    }

    [Fact]
    public void Seuls_les_signaux_de_la_norme_alertent()
    {
        SsdHealth Ssd(byte critical, int used, int spare) => new("SSD", "S", critical, used, spare, 10, 1, 1, 0);
        CheckState State(SsdHealth s) => WearData.Checks(new([new(s, [], [])], [], null, Start)).Single().State;

        Assert.Equal(CheckState.Ok, State(Ssd(0, 40, 100)));
        Assert.Equal(CheckState.Warning, State(Ssd(0, 100, 100)));
        Assert.Equal(CheckState.Important, State(Ssd(0, 20, 9))); // réserve sous le seuil
        Assert.Equal(CheckState.Important, State(Ssd(0x4, 20, 100))); // fiabilité dégradée
        Assert.Equal(CheckState.Unavailable, WearData.Checks(new([], [], null, Start)).Single().State);
    }

    [Fact]
    public void Rapport_batterie_de_Windows_lu_avec_son_historique()
    {
        const string ns = "http://schemas.microsoft.com/battery/2012";
        var report = XDocument.Parse($"""
            <BatteryReport xmlns="{ns}">
              <Batteries><Battery><Id> 5B10W51893 </Id><DesignCapacity>93540</DesignCapacity><FullChargeCapacity>84186</FullChargeCapacity><CycleCount>0</CycleCount></Battery></Batteries>
              <History>
                <HistoryEntry EndDate="2026-11-11T10:57:06Z" DesignCapacity="93540" FullChargeCapacity="93540" />
                <HistoryEntry EndDate="2026-11-18T10:57:06Z" DesignCapacity="93540" FullChargeCapacity="0" />
              </History>
            </BatteryReport>
            """);
        var battery = Assert.Single(WearReader.Parse(report));
        Assert.Equal(("5B10W51893", 93540L, 84186L), (battery.Name, battery.Design, battery.Full));
        Assert.Null(battery.Cycles); // 0 : Windows ne connaît pas le nombre de cycles
        Assert.Single(battery.History); // une capacité nulle n'est pas une mesure

        Assert.Empty(WearReader.Parse(XDocument.Parse($"<BatteryReport xmlns=\"{ns}\"><Batteries /></BatteryReport>")));
    }
}
