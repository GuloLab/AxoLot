using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoKit.Pulse;
using AxoKit.UI;

namespace AxoKit.Home;

/// <summary>Accueil : mesures en direct, constats classés par gravité avec leur preuve, et prochaine action conseillée.</summary>
public sealed class HomeView : DockPanel
{
    private readonly PulseView _pulse;
    private readonly TextBlock _status = AxoTheme.Text(Strings.HomeChecking, 14, secondary: true);
    private readonly Button _refresh = new() { Content = Strings.HomeRefresh };
    private readonly WrapPanel _live = new() { ItemSpacing = 12, LineSpacing = 12 };
    private readonly StackPanel _results = new() { Spacing = 12 };
    private readonly Check[][] _checks = [.. Checks.All.Select(_ => Array.Empty<Check>())];
    private readonly List<TextBlock> _proofs = [];
    private List<Check> _shown = [];
    private bool _running, _done;

    public HomeView(PulseView pulse)
    {
        _pulse = pulse;
        Margin = new Thickness(24, 16, 24, 16);
        _refresh.Click += (_, _) => RunChecks();
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        SetDock(_refresh, Dock.Right);
        var header = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 0, 14),
            Children = { new DockPanel { Children = { _refresh, AxoTheme.Text(Strings.HomeTitle, 26, weight: FontWeight.SemiBold) } }, _status },
        };
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(new ScrollViewer { Content = new StackPanel { Spacing = 16, Children = { _live, _results } } });
        pulse.Monitor.Updated += () => { if (IsEffectivelyVisible) Refresh(); };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is Window window) _pulse.Start(window);
        RunChecks();
    }

    private async void RunChecks()
    {
        if (_running) return;
        (_running, _refresh.IsEnabled) = (true, false);
        await Task.WhenAll(Checks.All.Select(async (check, i) =>
        {
            try { _checks[i] = await Task.Run(() => check.Run().ToArray()); }
            catch (Exception e) when (e is not OutOfMemoryException) // un contrôle en défaut ne masque pas les autres
            {
                _checks[i] = [new(CheckState.Unavailable, check.Name, e.Message)];
            }
            Refresh();
        }));
        (_running, _done, _refresh.IsEnabled) = (false, true, true);
        Refresh();
    }

    private void Refresh()
    {
        var monitor = _pulse.Monitor;
        var live = monitor.Summary().ToList();
        // Les tuiles et les constats sont gardés, seuls leurs textes changent toutes les 2 s :
        // le clavier, le défilement et un lecteur d'écran ne perdent pas leur place.
        if (live.Count != _live.Children.Count)
        {
            _live.Children.Clear();
            foreach (var _ in live)
            {
                var tile = AxoTheme.Card(new StackPanel
                {
                    Children = { AxoTheme.Text("", 13, secondary: true), AxoTheme.Text("", 24, weight: FontWeight.SemiBold), AxoTheme.Text("", 12, secondary: true) },
                });
                tile.MinWidth = 170;
                _live.Children.Add(tile);
            }
        }
        for (var i = 0; i < live.Count; i++)
        {
            var lines = ((StackPanel)((Border)_live.Children[i]).Child!).Children;
            (((TextBlock)lines[0]).Text, ((TextBlock)lines[1]).Text, ((TextBlock)lines[2]).Text) = (live[i].Title, live[i].Value, live[i].Name);
        }

        // Tri stable : à gravité égale, l'ordre des contrôles est conservé.
        var checks = Checks.Sensors(monitor.Sensors, monitor.Rule, monitor.IsFull, monitor.GpuPaused)
            .Concat(_checks.SelectMany(c => c)).OrderBy(c => c.State).ToList();
        var issues = checks.Where(c => c.State < CheckState.Unavailable).ToList();
        _status.Text = !_done ? Strings.HomeChecking : issues.Count == 0 ? Strings.HomeNothing : CountText(Strings.HomeCount, issues.Count);

        if (checks.Select(c => (c.State, c.Title)).SequenceEqual(_shown.Select(c => (c.State, c.Title))))
        {
            for (var i = 0; i < checks.Count; i++) _proofs[i].Text = checks[i].Proof;
            return;
        }
        _shown = checks;
        _proofs.Clear();
        _results.Children.Clear();
        // Les sections suivent l'ordre du tri : chaque preuve garde ainsi le même rang que son constat.
        if (issues.Count > 0)
        {
            var first = Section(Strings.HomeFirst, issues[..1], accent: true);
            first.BorderBrush = AxoTheme.Brush("AxoBrandCoral");
            _results.Children.Add(first);
        }
        if (issues.Count > 1) _results.Children.Add(Section(Strings.HomeOthers, issues[1..]));
        var unknown = checks.Where(c => c.State == CheckState.Unavailable).ToList();
        if (unknown.Count > 0) _results.Children.Add(Section(Strings.HomeUnknown, unknown));
        var fine = checks.Where(c => c.State == CheckState.Ok).ToList();
        if (fine.Count > 0)
            _results.Children.Add(new Expander { Header = CountText(Strings.HomeFine, fine.Count), HorizontalAlignment = HorizontalAlignment.Stretch, Content = Rows(fine) });
    }

    private static string CountText(string format, int count) => SensorText.Format(format, count);

    private Border Section(string title, List<Check> checks, bool accent = false)
    {
        var rows = Rows(checks, accent);
        rows.Children.Insert(0, AxoTheme.Text(title, 16, weight: FontWeight.SemiBold));
        return AxoTheme.Card(rows);
    }

    private StackPanel Rows(List<Check> checks, bool accent = false)
    {
        var rows = new StackPanel { Spacing = 14 };
        foreach (var check in checks)
        {
            var row = new DockPanel();
            if (check.Open != Destination.None)
            {
                var open = new Button { Content = Label(check.Open), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
                if (accent) open.Classes.Add("accent");
                AutomationProperties.SetName(open, $"{open.Content} : {check.Title}");
                open.Click += (_, _) => Go(check.Open);
                SetDock(open, Dock.Right);
                row.Children.Add(open);
            }
            var proof = AxoTheme.Text(check.Proof, 13, secondary: true);
            _proofs.Add(proof);
            row.Children.Add(new StackPanel { Spacing = 2, Children = { AxoTheme.Text(Prefix(check.State) + check.Title, 15), proof } });
            rows.Children.Add(row);
        }
        return rows;
    }

    private static string Prefix(CheckState state) => state switch
    {
        CheckState.Important => $"⚠ {Strings.HomeImportant} · ",
        CheckState.Warning => $"◐ {Strings.HomeWarning} · ",
        CheckState.Advice => $"→ {Strings.HomeAdvice} · ",
        CheckState.Unavailable => "— ",
        _ => "✓ ",
    };

    private static string Label(Destination open) => open switch
    {
        Destination.Cleaning => Strings.HomeGoCleaning,
        Destination.Startup => Strings.HomeGoStartup,
        Destination.Disk => Strings.HomeGoDisk,
        Destination.History => Strings.HomeGoHistory,
        Destination.Pulse => Strings.HomeGoPulse,
        _ => Strings.HomeGoUpdate,
    };

    private void Go(Destination open)
    {
        switch (open)
        {
            case Destination.Cleaning: AxoApp.Open(this, Strings.Care, 0); break;
            case Destination.Startup: AxoApp.Open(this, Strings.Care, 1); break;
            case Destination.Disk: AxoApp.Open(this, Strings.Care, 2); break;
            case Destination.History: AxoApp.Open(this, Strings.History); break;
            case Destination.Pulse: AxoApp.Open(this, Strings.Pulse); break;
            // Page des Paramètres de Windows : AxoKit n'y change rien.
            case Destination.WindowsUpdate: Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true })?.Dispose(); break;
        }
    }
}
