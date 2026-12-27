using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;
using Page = AxoLot.UI.Page;

namespace AxoLot.Screens.Tests;

/// <summary>La vraie fenêtre d'AxoLot, sans affichage. Tout ce qui écrit va dans un dossier jetable ; le reste lit ce PC sans le modifier.</summary>
public sealed class TestApp : IDisposable
{
    private readonly ConcurrentQueue<Exception> _failures = new();
    private readonly Dictionary<string, Control> _views = [];
    private readonly TaskCompletionSource<Window> _ready = new();
    private readonly Thread _thread;

    /// <summary>Avant la recherche des tests : leurs noms sont ceux des écrans.</summary>
    [ModuleInitializer]
    internal static void Choose()
    {
        Language.Use("fr");
        PulseModule.Platform = WindowsPulse.Platform("", ""); // l'écran Audit n'existe que là où le système donne ses réglages ; Sandbox la remplace avant tout affichage
    }

    /// <summary>Même liste que le programme AxoLot pour Windows.</summary>
    public static Page[] Pages =>
        [HomeModule.Page, .. CareWindows.Pages(() => new StorageView(part: true)), .. PulseModule.Pages, .. HomeModule.Understand, .. PulseModule.Settings(ScheduleSettings.Schedule, CareSettings.Simulation, AboutView.Language)];

    public Sandbox Files { get; } = new();

    public Window Window => _ready.Task.Result;

    public TestApp()
    {
        Files.Fill();
        Files.UseFakes();
        // L'écran garde sa vue : la retenir ici évite de la chercher dans la fenêtre.
        Page[] pages = [.. Pages.Concat(Broken.Pages).Concat(Files.Pages).Select(p => p with { CreateView = () => _views[p.Name] = p.CreateView() })];
        _thread = new(() =>
        {
            try
            {
                AppBuilder.Configure(() => new AxoApp("AxoLot", pages)).UseSkia().UseHarfBuzz().UseHeadless(new() { UseHeadlessDrawing = false }).WithInterFont()
                    .AfterSetup(_ => Dispatcher.UIThread.Post(() =>
                    {
                        Dispatcher.UIThread.UnhandledException += (_, e) =>
                        {
                            e.Handled = true;
                            _failures.Enqueue(e.Exception);
                        };
                        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } window }) _ready.SetResult(window);
                    }, DispatcherPriority.Background))
                    .StartWithClassicDesktopLifetime([]);
            }
            catch (Exception e) { _ready.TrySetException(e); }
        });
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Task.Wait();
    }

    /// <summary>Exécute le test sur le fil de l'interface. Une erreur qui aurait fermé l'application le fait échouer.</summary>
    public async Task Run(Func<Task> test)
    {
        _failures.Clear();
        await Dispatcher.UIThread.InvokeAsync(test);
        ThrowFailure();
    }

    private void ThrowFailure()
    {
        if (_failures.TryDequeue(out var failure)) ExceptionDispatchInfo.Throw(failure);
    }

    public async Task Until(Func<bool> done, string what, double seconds = 60)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            ThrowFailure();
            if (watch.Elapsed.TotalSeconds > seconds) throw new TimeoutException(what);
            await Task.Delay(20);
        }
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ContextIdle); // mise en page faite
        ThrowFailure();
    }

    /// <summary>Ouvre un écran et attend la fin de sa première lecture.</summary>
    public async Task<Control> Open(string page, double seconds = 60)
    {
        AxoApp.Open(page);
        var view = _views[page];
        await Ready(view, seconds);
        return view;
    }

    /// <summary>Un écran, ou une de ses parties, est inactif pendant son travail. L'accueil bloque seulement son bouton.</summary>
    public Task Ready(Control view, double seconds = 60) => Until(() => view.IsEffectivelyVisible && view.GetSelfAndVisualDescendants().OfType<DockPanel>().All(p => p.IsEnabled)
        && !All<Button>(view).Any(b => !b.IsEnabled && Name(b) == Strings.HomeRefresh), "l'écran n'a pas fini son travail", seconds);

    public static T[] All<T>(Visual root) where T : Control => [.. root.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible)];

    /// <summary>Le nom que lirait un lecteur d'écran.</summary>
    public static string Name(Control control) => ControlAutomationPeer.CreatePeerForElement(control).GetName();

    public static T Find<T>(Visual root, string name) where T : Control =>
        All<T>(root).FirstOrDefault(c => Name(c).StartsWith(name, StringComparison.Ordinal)) ?? throw new InvalidOperationException($"« {name} » introuvable parmi : {string.Join(" | ", All<T>(root).Select(Name))}");

    /// <summary>Un vrai clic de souris : un bouton caché, recouvert ou hors de la fenêtre ne réagit pas.</summary>
    public async Task Click(Control control)
    {
        control.BringIntoView();
        await Until(() => true, "");
        var window = (Window)TopLevel.GetTopLevel(control)!;
        var at = control.TranslatePoint(new(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        await Until(() => true, "");
    }

    public async Task Press(PhysicalKey key)
    {
        Window.KeyPressQwerty(key, RawInputModifiers.None);
        Window.KeyReleaseQwerty(key, RawInputModifiers.None);
        await Until(() => true, "");
    }

    /// <summary>Répond à la demande de confirmation.</summary>
    /// <returns>Le texte montré avant l'accord.</returns>
    public async Task<string> Answer(string button)
    {
        await Until(() => Window.OwnedWindows.Count == 1, "aucune confirmation demandée");
        var dialog = Window.OwnedWindows[0];
        var text = string.Join("\n", All<TextBlock>(dialog).Select(t => t.Text));
        await Click(Find<Button>(dialog, button));
        await Until(() => Window.OwnedWindows.Count == 0, "la confirmation reste ouverte");
        return text;
    }

    public void Dispose()
    {
        Dispatcher.UIThread.Post(Window.Close); // dernière fenêtre : l'application s'arrête comme chez l'utilisateur
        _thread.Join();
        Files.Dispose();
    }
}
