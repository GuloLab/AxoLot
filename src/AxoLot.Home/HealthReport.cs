using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.Home;

internal sealed record ReportSection(string Title, string Intro, IReadOnlyList<(string Left, string Right)> Rows);

/// <summary>Carnet de santé : une page HTML autonome, sans script ni fichier chargé depuis Internet.</summary>
internal static partial class HealthReport
{
    private const int MaxEvents = 200;

    private const string Style = "body{margin:0;background:#fff;color:#1b1f24;font:15px/1.5 'Segoe UI',system-ui,sans-serif}main{max-width:900px;margin:auto;padding:32px 20px}"
        + "h1{font-size:28px;margin:0}h2{font-size:19px;margin:32px 0 8px;border-bottom:2px solid #c2402f;padding-bottom:4px}p{color:#4a5360;margin:4px 0 10px}"
        + "table{width:100%;border-collapse:collapse}th,td{text-align:left;vertical-align:top;padding:7px 12px 7px 0;border-bottom:1px solid #e2e6ea;overflow-wrap:anywhere}"
        + "th{width:38%;font-weight:600}@media print{tr{break-inside:avoid}}";

    /// <param name="mask">Remplace ce qui désigne la personne ou son PC.</param>
    public static string Build(IReadOnlyList<ReportSection> sections, DateTimeOffset now, Func<string, string> mask)
    {
        string Text(string text) => WebUtility.HtmlEncode(mask(text)).Replace("\n", "<br>", StringComparison.Ordinal);
        var html = new StringBuilder("<!DOCTYPE html><html lang=\"" + Language.Current + "\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\">")
            .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">")
            .Append("<title>").Append(Text(Strings.ReportTitle)).Append("</title><style>").Append(Style).Append("</style></head><body><main><h1>").Append(Text(Strings.ReportTitle))
            .Append("</h1><p>").Append(Text(CareText.Format(Strings.ReportDate, now.LocalDateTime))).Append("</p>");
        foreach (var section in sections)
        {
            html.Append("<section><h2>").Append(Text(section.Title)).Append("</h2>");
            if (section.Intro.Length > 0) html.Append("<p>").Append(Text(section.Intro)).Append("</p>");
            if (section.Rows.Count > 0)
            {
                html.Append("<table>");
                foreach (var (left, right) in section.Rows) html.Append("<tr><th scope=\"row\">").Append(Text(left)).Append("</th><td>").Append(Text(right)).Append("</td></tr>");
                html.Append("</table>");
            }
            html.Append("</section>");
        }
        return html.Append("</main></body></html>").ToString();
    }

    public static Func<string, string> Masker()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // Le nom du dossier diffère souvent de celui du compte.
        return Masker(Environment.MachineName, profile, Environment.UserName, Path.GetFileName(profile));
    }

    internal static Func<string, string> Masker(string machine, string profile, params string[] users)
    {
        // Les plus longs d'abord : « Paul-PC » ne doit pas devenir « [utilisateur]-PC ».
        var names = users.Select(u => (From: u, To: Strings.ReportMaskUser)).Append((profile, OperatingSystem.IsWindows() ? "%USERPROFILE%" : "~")).Append((machine, Strings.ReportMaskPc))
            .Where(n => n.Item1.Trim().Length > 1).DistinctBy(n => n.Item1.ToUpperInvariant()).OrderByDescending(n => n.Item1.Length).ToList();
        return text =>
        {
            foreach (var (from, to) in names)
                // Mot entier : un compte « max » ne doit pas abîmer « maximum ».
                text = Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(from)}(?![\p{{L}}\p{{N}}])", to, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            text = UserFolder().Replace(text, "$1" + Strings.ReportMaskUser);
            return Identifier().Replace(text, Strings.ReportMaskId);
        };
    }

    /// <summary>Même contenu que les écrans, sans nouvelle mesure.</summary>
    public static List<ReportSection> Gather(IReadOnlyList<Check> checks, IReadOnlyList<(string Left, string Right)> sensors, string access)
    {
        var facts = Facts.Read();
        var system = PulseModule.Platform!.Facts();
        var recent = facts.Events.Where(e => e.Time > DateTimeOffset.Now.AddDays(-30)).ToList();
        var stories = facts.Crashes.Take(10).Select(facts.Explain).ToList();
        var wear = WearData.Lines(WearData.Read(DateTimeOffset.Now));
        var drives = HomeModule.Platform.Drives()
            .Select(d => (HomeModule.Label(d), CareText.Format(Strings.HomeUsed, CareText.Size(d.TotalSize - d.TotalFreeSpace), CareText.Size(d.TotalSize))));
        var boots = facts.Measures.Where(m => m.Kind == EventKind.Boot).Take(5)
            .Select(m => (CareText.Format(Strings.ReportBoot, m.Time.LocalDateTime), CareText.Format(Strings.CompareSeconds, m.Value!.Value / 1000)));
        return
        [
            new(CareText.Os("ReportPc"), "",
            [
                (Strings.ReportModel, system.Model ?? Strings.Unavailable), (Strings.KindCpu, system.Processor ?? Strings.Unavailable), (Strings.KindMemory, CareText.Size(system.Memory)),
                (Strings.ReportSystem, system.System), .. OperatingSystem.IsMacOS() ? [] : new[] { ("BIOS", system.Bios ?? Strings.Unavailable) }, .. drives, .. boots,
            ]),
            new(Strings.ReportChecks, Strings.ReportChecksText, [.. checks.OrderBy(c => c.State).Select(c => (c.Title, $"{CareText.Get("Report" + c.State)} · {c.Proof}"))]),
            new(Strings.ReportSensors, access, sensors),
            new(Strings.WearTab, CareText.Format(Strings.WearSources, SsdHealth.Source, HomeModule.Platform.BatterySource), [.. wear.Select(w => (w.Title, $"{w.Badge} · {w.Details}"))]),
            new(Strings.CrashTab, stories.Count == 0 ? Strings.CrashNone : Strings.ReportCrashes, [.. stories.Select(s => ($"{FactText.CrashTime(s.Crash)}\n{FactText.Title(s.Crash)}",
                $"{FactText.Trust(s.Confidence)} · {FactText.Cause(s)}\n{string.Join("\n", FactText.Evidence(s))}"))]),
            new(Strings.ReportTimeline, recent.Count > MaxEvents ? CareText.Format(Strings.TimelineLimit, recent.Count, MaxEvents) : CareText.Os("TimelineIntro"),
                [.. recent.Take(MaxEvents).Select(e => ($"{FactText.When(e)}\n{FactText.Kind(e.Kind)}", $"{FactText.Title(e)}\n{FactText.Detail(e)}".Trim()))]),
        ];
    }

    [GeneratedRegex(@"([a-z]:\\users\\|(?<![\w.])/(?:home|Users)/)[^\\/<>\n]+", RegexOptions.IgnoreCase)]
    private static partial Regex UserFolder();

    /// <summary>Adresses e-mail, identifiants de compte, adresses MAC et adresses du réseau local (192.168, 172.16).
    /// Les adresses en 10.x sont laissées : rien ne les distingue d'une version de Windows.</summary>
    [GeneratedRegex(@"[\w.+-]+@[\w-]+\.[\w.-]+|S-1-5-21(-\d+)+|\b([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b|\b(192\.168|172\.(1[6-9]|2\d|3[01]))\.\d{1,3}\.\d{1,3}\b")]
    private static partial Regex Identifier();
}

public sealed class HealthReportView : ActionView
{
    private readonly PulseHost _pulse;
    private readonly CheckBox _mask = new() { Content = Strings.ReportMask, IsChecked = true };
    private readonly Button _save = AxoTheme.Button(Strings.ReportSave, Icons.File, accent: true);

    public HealthReportView(PulseHost pulse) : base(Strings.ReportTitle, Strings.ReportIntro)
    {
        _pulse = pulse;
        _save.HorizontalAlignment = HorizontalAlignment.Left;
        _save.Click += (_, _) => Run(SaveAsync);
        List.Children.Add(AxoTheme.Card(new StackPanel { Spacing = 12, Children = { AxoTheme.Heading(Strings.ReportContent), AxoTheme.Text(Strings.ReportContentText, 13, secondary: true) } }));
        List.Children.Add(AxoTheme.Card(new StackPanel { Spacing = 12, Children = { _mask, AxoTheme.Text(Strings.ReportMaskText, 13, secondary: true), _save } }));
        Children.Add(AxoTheme.Scroll(List));
    }

    protected override Task LoadAsync()
    {
        _pulse.Start(this);
        return Task.CompletedTask;
    }

    private async Task<string?> SaveAsync()
    {
        var file = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(new()
        {
            SuggestedFileName = CareText.Format(Strings.ReportFile, DateTime.Now) + ".html", DefaultExtension = "html",
            FileTypeChoices = [new FilePickerFileType("HTML") { Patterns = ["*.html"] }],
        });
        if (file is null) return null;
        var mask = _mask.IsChecked == true ? HealthReport.Masker() : t => t;
        var monitor = _pulse.Monitor; // lu ici : ses listes n'appartiennent qu'au fil de l'interface
        var live = Checks.Sensors(monitor.Sensors, monitor.Rule, monitor.IsFull || monitor.Platform.Full is null, monitor.GpuPaused).ToList();
        var sensors = monitor.Sensors.Where(s => !s.Reading.IsDetail && s.Reading.Unit is SensorUnit.Temperature or SensorUnit.Fan or SensorUnit.Level && s.Stats.Max is not null)
            .Select(s => ($"{SensorText.Name(s.Reading.Hardware)} · {SensorText.Name(s.Reading.Name)}", CareText.Format(Strings.ReportRange,
                SensorText.Value(s.Reading.Unit, s.Reading.Value), SensorText.Value(s.Reading.Unit, s.Stats.Min), SensorText.Value(s.Reading.Unit, s.Stats.Max)))).ToList();
        var access = monitor.Platform.Full is null ? PulseModule.Kernel : monitor.IsFull ? Strings.PulseFull : Strings.PulseLimited;
        var html = await Task.Run(() => HealthReport.Build(HealthReport.Gather([.. live, .. Checks.RunAll()], sensors, access), DateTimeOffset.Now, mask));
        await using (var stream = await file.OpenWriteAsync())
        {
            stream.SetLength(0);
            await stream.WriteAsync(Encoding.UTF8.GetBytes(html));
        }
        return CareText.Format(Strings.ReportSaved, file.Name);
    }
}
