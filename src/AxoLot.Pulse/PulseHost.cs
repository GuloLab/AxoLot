using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <summary>Ce qui vit aussi longtemps que la fenêtre, quel que soit l'écran affiché : relevés, alertes, mini-fenêtre et zone de notification.</summary>
public sealed class PulseHost
{
    private string? _notice;
    private Window? _window;
    private MiniWindow? _mini;
    private TrayIcon? _tray;
    private bool _installing;

    public PulseHost(PulsePlatform platform)
    {
        Monitor = new(platform);
        Rest = new(Monitor);
        Monitor.Updated += UpdateTray;
        Monitor.AlertRaised += alert => new NoticeWindow("AxoPulse", Strings.PulseAlertTitle, SensorText.Alert(alert), TimeSpan.FromSeconds(20)).Show();
    }

    /// <summary>GNOME n'affiche pas de zone de notification : une fenêtre cachée y serait introuvable.</summary>
    internal static bool HasTray => OperatingSystem.IsWindows();

    public PulseMonitor Monitor { get; }

    internal RestAudit Rest { get; }

    /// <summary>Capteur choisi depuis un autre écran, montré à l'ouverture de la page Capteurs.</summary>
    internal SensorState? Selected { get; set; }

    private event Action? NoticeChanged;

    /// <summary>Lance les relevés, au premier écran qui en a besoin.</summary>
    public void Start(Visual view)
    {
        if (_window is not null || TopLevel.GetTopLevel(view) is not Window window) return;
        _window = window;
        window.PropertyChanged += (_, change) =>
        {
            if (change.Property == Window.WindowStateProperty && window.WindowState == WindowState.Minimized && HasTray && Monitor.Settings.MinimizeToTray)
                HideToTray();
        };
        window.Closed += (_, _) =>
        {
            _mini?.Close();
            _tray?.Dispose();
            Monitor.Dispose();
        };
        _ = Monitor.StartAsync();
    }

    internal void Open(SensorState sensor)
    {
        Selected = sensor;
        AxoApp.Open(Strings.SensorsTab);
    }

    /// <summary>En-tête des écrans de monitoring : état des relevés et bouton d'accès complet.</summary>
    internal Control Header(ScreenTitle title, params Control[] actions)
    {
        var status = AxoTheme.Text(Strings.PulseStarting, 13, secondary: true);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var full = AxoTheme.Button(Strings.PulseGoFull, Icons.Shield, accent: true);
        full.Click += (_, _) => GoFull();
        var starting = false;
        void Refresh()
        {
            full.IsVisible = !Monitor.IsFull && Monitor.Platform.Full is not null;
            full.IsEnabled = !Monitor.IsStartingFull && !_installing;
            if (starting != Monitor.IsStartingFull)
                AxoTheme.SetContent(full, (starting = Monitor.IsStartingFull) ? Strings.PulseGoingFull : Strings.PulseGoFull, Icons.Shield);
            string?[] lines =
            [
                Monitor.Sensors.Count == 0 ? Strings.PulseStarting : Monitor.Platform.Full is null ? Strings.PulseKernel : Monitor.IsFull ? Strings.PulseFull : Strings.PulseLimited,
                Monitor.GpuPaused ? Strings.PulseGpuPaused : null, Monitor.Message, _notice,
            ];
            status.Text = string.Join("\n", lines.Where(s => s is not null));
        }
        Monitor.Updated += Refresh;
        NoticeChanged += Refresh;
        Refresh();
        return AxoTheme.Header(title, status, [.. actions, full]);
    }

    internal void ToggleMini()
    {
        if (_mini is not null)
        {
            _mini.Close();
            return;
        }
        _mini = new(Monitor);
        _mini.Closed += (_, _) => _mini = null;
        _mini.Show();
    }

    internal async void Export()
    {
        if (!Monitor.HasHistory)
        {
            Notify(Strings.PulseNothingToExport);
            return;
        }
        var file = await _window!.StorageProvider.SaveFilePickerAsync(new()
        {
            SuggestedFileName = $"AxoPulse-{DateTime.Now:yyyy-MM-dd-HHmm}.csv",
            DefaultExtension = "csv",
            FileTypeChoices = [new FilePickerFileType("CSV") { Patterns = ["*.csv"] }],
        });
        if (file is null) return;
        try
        {
            await using var stream = await file.OpenWriteAsync();
            Notify(SensorText.Format(Strings.PulseExported, await Monitor.ExportAsync(stream)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Notify(e.Message); }
    }

    private void Notify(string? notice)
    {
        _notice = notice;
        NoticeChanged?.Invoke();
    }

    private async void GoFull()
    {
        Notify(null);
        if (Monitor.Platform.Full is not { } full || (!full.DriverInstalled() && !await InstallDriverAsync(full))) return;
        await Monitor.StartFullAsync();
    }

    /// <summary>Passe par le moteur de sécurité : confirmation, journal et désinstallation depuis l'historique.</summary>
    private async Task<bool> InstallDriverAsync(FullReadings full)
    {
        if (!await ConfirmDialog.AskAsync(_window!, Strings.PulseInstallDriver)) return false;
        _installing = true;
        Notify(null);
        string? error = null;
        try
        {
            var result = await Task.Run(full.Install);
            error = result.Error;
            return result.State == ActionState.Verified;
        }
        catch (Exception e) when (e is SafetyException or IOException or Microsoft.Data.Sqlite.SqliteException)
        {
            error = e.Message;
            return false;
        }
        finally
        {
            _installing = false;
            Notify(error);
        }
    }

    private void HideToTray()
    {
        if (_tray is null)
        {
            var show = new NativeMenuItem(Strings.PulseShow);
            show.Click += (_, _) => Restore();
            var quit = new NativeMenuItem(Strings.PulseQuit);
            quit.Click += (_, _) => (Application.Current!.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
            _tray = new() { Icon = _window!.Icon, Menu = [show, quit] };
            _tray.Clicked += (_, _) => Restore();
        }
        _tray.IsVisible = true;
        UpdateTray();
        _window!.Hide();
    }

    private void Restore()
    {
        _window!.Show();
        _window.WindowState = WindowState.Normal;
        _window.Activate();
        _tray!.IsVisible = false;
    }

    private void UpdateTray()
    {
        if (_tray is not { IsVisible: true }) return;
        var cards = Cards.Build(Monitor.Sensors);
        string Main(HardwareKind kind) => cards.Where(c => c.Kind == kind).SelectMany(c => c.Metrics).FirstOrDefault(m => m.Reading.Value is not null) is { } m
            ? SensorText.Value(m.Reading.Unit, m.Reading.Value) : "—";
        _tray.ToolTipText = SensorText.Format(Strings.PulseTrayText, Main(HardwareKind.Cpu), Main(HardwareKind.Gpu));
    }
}
