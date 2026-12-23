using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.Home;

/// <summary>Accueil : contrôles passés, mesures en direct, constats avec leur preuve, accès rapides et activité.</summary>
public sealed class HomeView : DockPanel
{
    private readonly PulseHost _pulse;
    private readonly TextBlock _status = AxoTheme.Text(Strings.HomeChecking, 13, secondary: true);
    private readonly Button _refresh = AxoTheme.Button(Strings.HomeRefresh, Icons.Refresh);
    private readonly Ring _ring = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _ringText = AxoTheme.Text("", 12, secondary: true);
    private readonly TextBlock _freed = AxoTheme.Text("—"), _kept = AxoTheme.Text("—"), _last = AxoTheme.Text("—"), _lastText = AxoTheme.Text(Strings.HomeLast, 12, secondary: true);
    private readonly AutoGrid _live = new(150);
    private readonly StackPanel _results = new() { Spacing = 14 }, _activity = new() { Spacing = 10 }, _storage = new() { Spacing = 14 };
    private readonly Check[][] _checks = [.. Checks.All.Select(_ => Array.Empty<Check>())];
    private readonly List<TextBlock> _proofs = [];
    private List<Check> _shown = [];
    private bool _running, _done;

    public HomeView(PulseHost pulse)
    {
        _pulse = pulse;
        _refresh.Click += (_, _) => RunChecks();
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var header = AxoTheme.Header(new ScreenTitle(Strings.Home, Strings.HomeTitle), _status, _refresh);
        SetDock(header, Dock.Top);
        Children.Add(header);

        _ringText.TextAlignment = TextAlignment.Center;
        var quick = new AutoGrid(96, 10)
        {
            Children =
            {
                Quick(Icons.Clean, Strings.CleanTab), Quick(Icons.Startup, Strings.StartupTab),
                Quick(Icons.Update, Strings.UpdatesTab), Quick(HomeModule.Platform.Quick.Icon, HomeModule.Platform.Quick.Page),
            },
        };
        Children.Add(AxoTheme.Scroll(new StackPanel
        {
            Spacing = 14,
            Children =
            {
                Welcome(),
                new AutoGrid(150)
                {
                    Children =
                    {
                        AxoTheme.Card(new StackPanel { Spacing = 8, Children = { _ring, _ringText } }),
                        AxoTheme.Tile(Icons.Disk, "AxoBrandCoral", _freed, AxoTheme.Text(Strings.HomeFreed, 12, secondary: true)),
                        AxoTheme.Tile(Icons.Archive, "AxoCareMint", _kept, AxoTheme.Text(Strings.HomeKept, 12, secondary: true)),
                        AxoTheme.Tile(Icons.Clock, "AxoPulseCyan", _last, _lastText),
                    },
                },
                _live,
                _results,
                new AutoGrid(380) { Children = { Titled(Strings.HomeQuick, quick), Titled(Strings.HomeActivity, _activity) } },
                Titled(Strings.HomeStorage, _storage),
            },
        }));
        pulse.Monitor.Updated += () => { if (IsEffectivelyVisible) Refresh(); };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _pulse.Start(this);
        RunChecks();
    }

    /// <summary>À la première ouverture seulement : ce que fait AxoLot, ce qu'il ne fait pas, par où commencer.</summary>
    private Border Welcome()
    {
        var done = AxoTheme.Button(Strings.WelcomeDone, accent: true);
        done.HorizontalAlignment = HorizontalAlignment.Left;
        var card = AxoTheme.Card(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                AxoTheme.Text(Strings.WelcomeTitle, 18, weight: FontWeight.SemiBold), AxoTheme.Text(Strings.WelcomeDoes), AxoTheme.Text(Strings.WelcomeNever),
                AxoTheme.Text(CareText.Format(Strings.WelcomeStart, OperatingSystem.IsMacOS() ? "⌘K" : "Ctrl+K")), done,
            },
        });
        card.IsVisible = !_pulse.Monitor.Settings.Welcomed;
        done.Click += (_, _) => _pulse.Monitor.Change(s => s.Welcomed = true);
        _pulse.Monitor.SettingsChanged += () => card.IsVisible = !_pulse.Monitor.Settings.Welcomed;
        return card;
    }

    private static Border Titled(string title, Control content) =>
        AxoTheme.Card(new StackPanel { Spacing = 14, Children = { AxoTheme.Heading(title), content } });

    private static Button Quick(string icon, string page)
    {
        var mark = AxoTheme.Icon(icon, 20, AxoTheme.Brush("AxoAccent"));
        var label = AxoTheme.Text(page, 13);
        label.TextAlignment = TextAlignment.Center;
        mark.HorizontalAlignment = label.HorizontalAlignment = HorizontalAlignment.Center;
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Padding = new Thickness(8, 14),
            Content = new StackPanel { Spacing = 8, Children = { mark, label } },
        };
        AutomationProperties.SetName(button, page);
        button.Click += (_, _) => { if (OperatingSystem.IsMacOS() && page == Strings.UpdatesTab) HomeModule.Platform.OpenUpdates(); else AxoApp.Open(page); };
        return button;
    }

    private async void RunChecks()
    {
        if (_running) return;
        (_running, _refresh.IsEnabled) = (true, false);
        ShowStorage();
        await Task.WhenAll(Checks.All.Select(async (check, i) =>
        {
            try { _checks[i] = await Task.Run(() => check.Run().ToArray()); }
            catch (Exception e) when (e is not OutOfMemoryException) // un contrôle en défaut ne masque pas les autres
            {
                _checks[i] = [new(CheckState.Unavailable, check.Name, e.Message)];
            }
            Refresh();
        }).Append(ShowActivityAsync()));
        (_running, _done, _refresh.IsEnabled) = (false, true, true);
        Refresh();
    }

    private void ShowStorage()
    {
        _storage.Children.Clear();
        foreach (var drive in HomeModule.Platform.Drives())
        {
            var used = drive.TotalSize - drive.TotalFreeSpace;
            var value = AxoTheme.Text(CareText.Format(Strings.HomeUsed, CareText.Size(used), CareText.Size(drive.TotalSize)), 13, secondary: true);
            var icon = AxoTheme.Icon(Icons.Disk, 16, AxoTheme.Brush("AxoTextSecondary"));
            icon.Margin = new Thickness(0, 0, 10, 0);
            SetDock(value, Dock.Right);
            var share = (double)used / drive.TotalSize;
            _storage.Children.Add(new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new DockPanel { Children = { value, icon, AxoTheme.Text(OperatingSystem.IsWindows() ? $"{drive.Name} {drive.VolumeLabel}" : HomeModule.Label(drive), 13, weight: FontWeight.SemiBold) } },
                    // Même seuil que le constat « disque presque plein », qui l'écrit aussi en toutes lettres.
                    AxoTheme.Meter(share, share > 0.9 ? "AxoStatusPartial" : "AxoStatusReversible"),
                },
            });
        }
    }

    private async Task ShowActivityAsync()
    {
        Activity activity;
        try { activity = await Task.Run(Activity.Read); }
        catch (Exception e) when (CareText.IsExpected(e))
        {
            _activity.Children.Clear();
            _activity.Children.Add(AxoTheme.Text(e.Message, 13, secondary: true));
            return;
        }
        (_freed.Text, _kept.Text) = (CareText.Size(activity.Freed), CareText.Size(activity.Kept));
        _last.Text = activity.Recent.Count == 0 ? Strings.HomeNever : Activity.Ago(DateTimeOffset.Now - activity.Recent[0].Time);
        _activity.Children.Clear();
        if (activity.Recent.Count == 0) _activity.Children.Add(AxoTheme.Text(Strings.HistoryEmpty, 13, secondary: true));
        foreach (var (time, text, count) in activity.Recent)
        {
            var ago = AxoTheme.Text(Activity.Ago(DateTimeOffset.Now - time), 12, secondary: true);
            var icon = AxoTheme.Icon(Icons.History, 15, AxoTheme.Brush("AxoTextSecondary"));
            icon.Margin = new Thickness(0, 0, 10, 0);
            ago.Margin = new Thickness(12, 0, 0, 0);
            SetDock(ago, Dock.Right);
            _activity.Children.Add(new DockPanel { Children = { ago, icon, AxoTheme.Text(count > 1 ? $"{text} ({count:N0})" : text, 13).OneLine() } });
        }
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
                    Children = { AxoTheme.Text("", 12, secondary: true), AxoTheme.Text("", 22, weight: FontWeight.SemiBold), AxoTheme.Text("", 12, secondary: true) },
                });
                _live.Children.Add(tile);
            }
        }
        for (var i = 0; i < live.Count; i++)
        {
            var lines = ((StackPanel)((Border)_live.Children[i]).Child!).Children;
            (((TextBlock)lines[0]).Text, ((TextBlock)lines[1]).Text, ((TextBlock)lines[2]).Text) = (live[i].Title, live[i].Value, live[i].Name);
        }

        // Tri stable : à gravité égale, l'ordre des contrôles est conservé.
        var checks = Checks.Sensors(monitor.Sensors, monitor.Rule, monitor.IsFull || monitor.Platform.Full is null, monitor.GpuPaused)
            .Concat(_checks.SelectMany(c => c)).OrderBy(c => c.State).ToList();
        var issues = checks.Where(c => c.State < CheckState.Unavailable).ToList();
        var fine = checks.Where(c => c.State == CheckState.Ok).ToList();
        var unknown = checks.Where(c => c.State == CheckState.Unavailable).ToList();
        _status.Text = !_done ? Strings.HomeChecking : issues.Count == 0 ? Strings.HomeNothing : SensorText.Format(Strings.HomeCount, issues.Count);
        // Un décompte, pas une note : les contrôles non vérifiés ne comptent pas comme bons.
        _ring.Show(checks.Count == 0 ? null : (double)fine.Count / checks.Count, SensorText.Format(Strings.HomeRing, fine.Count, checks.Count), "");
        _ringText.Text = SensorText.Format(Strings.HomeRingText, fine.Count, checks.Count, unknown.Count);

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
            var first = Titled(Strings.HomeFirst, Rows(issues[..1], accent: true));
            first.BorderBrush = AxoTheme.Brush("AxoAccent");
            _results.Children.Add(first);
        }
        if (issues.Count > 1) _results.Children.Add(Titled(Strings.HomeOthers, Rows(issues[1..])));
        if (unknown.Count > 0) _results.Children.Add(Titled(Strings.HomeUnknown, Rows(unknown)));
        if (fine.Count > 0)
            _results.Children.Add(new Expander { Header = SensorText.Format(Strings.HomeFine, fine.Count), HorizontalAlignment = HorizontalAlignment.Stretch, Content = Rows(fine) });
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
                AutomationProperties.SetName(open, $"{open.Content}{Strings.Colon}{check.Title}");
                open.Click += (_, _) => Go(check.Open);
                SetDock(open, Dock.Right);
                row.Children.Add(open);
            }
            var (icon, color, state) = Look(check.State);
            var tile = AxoTheme.IconTile(icon, color, 36);
            (tile.Margin, tile.VerticalAlignment) = (new Thickness(0, 0, 14, 0), VerticalAlignment.Top);
            row.Children.Add(tile);
            var proof = AxoTheme.Text(check.Proof, 13, secondary: true);
            _proofs.Add(proof);
            row.Children.Add(new StackPanel { Spacing = 2, Children = { AxoTheme.Text(state is null ? check.Title : $"{state} · {check.Title}", 14, weight: FontWeight.SemiBold), proof } });
            rows.Children.Add(row);
        }
        return rows;
    }

    private static (string Icon, string Color, string? State) Look(CheckState state) => state switch
    {
        CheckState.Important => (Icons.Warning, "AxoStatusIrreversible", Strings.HomeImportant),
        CheckState.Warning => (Icons.Warning, "AxoStatusPartial", Strings.HomeWarning),
        CheckState.Advice => (Icons.Info, "AxoPulseCyan", Strings.HomeAdvice),
        CheckState.Unavailable => (Icons.Unknown, "AxoTextSecondary", null),
        _ => (Icons.Ok, "AxoStatusReversible", null),
    };

    private static string Label(Destination open) => open switch
    {
        Destination.Cleaning => Strings.HomeGoCleaning,
        Destination.Startup => Strings.HomeGoStartup,
        Destination.Disk => CareText.Os("HomeGoDisk"),
        Destination.History => Strings.HomeGoHistory,
        Destination.Quarantine => Strings.HomeGoQuarantine,
        Destination.Pulse => Strings.HomeGoPulse,
        Destination.Security => Strings.HomeGoSecurity,
        Destination.Crashes => Strings.TimelineExplain,
        Destination.Wear => Strings.HomeGoWear,
        _ => CareText.Os("HomeGoUpdate"),
    };

    private static void Go(Destination open)
    {
        if (open == Destination.WindowsUpdate) HomeModule.Platform.OpenUpdates();
        else AxoApp.Open(open switch
        {
            Destination.Cleaning => Strings.CleanTab,
            Destination.Startup => Strings.StartupTab,
            Destination.Disk => OperatingSystem.IsWindows() ? Strings.DiskTab : OperatingSystem.IsMacOS() ? Strings.CleanTab : Strings.SpaceTab,
            Destination.History => Strings.History,
            Destination.Quarantine => Strings.QuarTab,
            Destination.Security => Strings.SecurityTab,
            Destination.Crashes => Strings.CrashTab,
            Destination.Wear => Strings.WearTab,
            _ => Strings.PerformanceTab,
        });
    }
}
