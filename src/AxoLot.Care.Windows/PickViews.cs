using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Recherche à la demande, choix ligne par ligne, puis une seule action sur ce qui est coché. Rien n'est coché d'office.</summary>
public abstract class PickView : ActionView
{
    private const int MaxRows = 200, MaxNames = 15;

    protected sealed record Item(string Id, string Title, string Details, string Icon, long Size, string? Badge = null, Action? Show = null, string? ShowText = null);

    /// <param name="Run">« Retirer {0} élément(s) » sur le bouton.</param>
    protected sealed record Texts(string Title, string Intro, string Ready, string Found, string None, string NoneText, string Run, string Confirm);

    private readonly Texts _texts;
    private readonly Button _run;
    private readonly HashSet<string> _selected = [];
    private List<Item>? _found;

    protected PickView(Texts texts) : this(texts, AxoTheme.Button(Strings.UpdatesSearch, Icons.Refresh, accent: true), new() { IsVisible = false, Classes = { "accent" } }) { }

    private PickView(Texts texts, Button search, Button run) : base(texts.Title, texts.Intro, search, run)
    {
        (_texts, _run) = (texts, run);
        search.Click += (_, _) => Run(SearchAsync);
        run.Click += (_, _) => Run(ApplyAsync);
        Children.Add(AxoTheme.Scroll(List));
    }

    /// <summary>Lecture seule, hors du fil d'affichage.</summary>
    protected abstract List<Item> Find();

    protected abstract List<ActionRequest> Requests(IReadOnlyCollection<string> ids);

    private async Task<string?> SearchAsync()
    {
        _selected.Clear();
        _found = await Task.Run(Find);
        return CareText.Format(_texts.Found, _found.Count, CareText.Size(_found.Sum(i => i.Size)));
    }

    protected override Task LoadAsync()
    {
        List.Children.Clear();
        Update();
        if (_found is null) List.Children.Add(AxoTheme.Empty(Icons.Info, Strings.UpdatesReady, _texts.Ready));
        else if (_found.Count == 0) List.Children.Add(Row(Icons.Ok, "AxoStatusReversible", _texts.None, _texts.NoneText));
        else ShowRows(_found);
        return Task.CompletedTask;
    }

    private void ShowRows(List<Item> found)
    {
        var boxes = new List<CheckBox>();
        Header(CareText.Format(found.Count > MaxRows ? Strings.SystemLimit : Strings.SystemCount, found.Count, MaxRows), Action(Strings.RegAll, _texts.Title, () =>
        {
            var check = boxes.Exists(b => b.IsChecked != true);
            foreach (var box in boxes) box.IsChecked = check;
        }));
        foreach (var item in found.Take(MaxRows))
        {
            var box = new CheckBox { IsChecked = _selected.Contains(item.Id), MinWidth = 0 };
            AutomationProperties.SetName(box, item.Title);
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked == true) _selected.Add(item.Id);
                else _selected.Remove(item.Id);
                Update();
            };
            boxes.Add(box);
            var right = new List<Control>();
            if (item.Show is { } show) right.Add(Action(item.ShowText ?? Strings.DiskOpen, item.Title, show));
            List.Children.Add(Row(item.Icon, "AxoTextSecondary", item.Title, item.Badge is { } badge ? item.Details + "\n" + badge : item.Details, [.. right, box]));
        }
    }

    private void Update()
    {
        _run.IsVisible = _selected.Count > 0;
        AxoTheme.SetContent(_run, CareText.Format(_texts.Run, _selected.Count), Icons.Archive);
    }

    private async Task<string?> ApplyAsync()
    {
        string? message = null;
        var chosen = _found!.Where(i => _selected.Contains(i.Id)).ToList();
        var names = string.Join("\n", chosen.Take(MaxNames).Select(i => "• " + i.Title)) + (chosen.Count > MaxNames ? "\n…" : "");
        var requests = await Task.Run(() => Requests(_selected));
        var results = await ApplyAsync(requests, admin: false, CareText.Format(_texts.Confirm, chosen.Count, names, CareText.Size(chosen.Sum(i => i.Size))), text => message = text);
        if (results is null) return message;
        // L'état réel fait foi : un fichier utilisé, donc laissé en place, reste proposé.
        await SearchAsync();
        return message;
    }
}

/// <summary>Dossiers sans aucun fichier, dans les dossiers personnels.</summary>
public sealed class EmptyFoldersView() : PickView(new(Strings.EmptyTitle, Strings.EmptyIntro, Strings.EmptyReady, Strings.EmptyFound, Strings.EmptyNone, Strings.EmptyNoneText, Strings.EmptyRun, Strings.EmptyConfirm))
{
    protected override List<Item> Find() => [.. EmptyFolders.Find().Select(f => new Item(f.Path, Path.GetFileName(f.Path), Path.GetDirectoryName(f.Path)!, Icons.Folder, 0,
        f.Inside > 0 ? CareText.Format(Strings.EmptyInside, f.Inside) : null, () => DiskView.Reveal(f.Path)))];

    protected override List<ActionRequest> Requests(IReadOnlyCollection<string> ids) =>
        [.. ids.Select(p => new ActionRequest(ActionKind.RemoveEmptyFolder, p, null, CareText.Format(Strings.EmptyAction, Path.GetFileName(p)), Risk.Low, EmptyFolders.Source))];
}

/// <summary>Téléchargements que rien n'a modifiés depuis un mois.</summary>
public sealed class DownloadsView() : PickView(new(Strings.DownTitle, CareText.Format(Strings.DownIntro, OldDownloads.Days), Strings.DownReady, Strings.DownFound, Strings.DownNone, CareText.Format(Strings.DownNoneText, OldDownloads.Days), Strings.DownRun, Strings.DownConfirm))
{
    private Dictionary<string, OldItem> _items = [];

    protected override List<Item> Find()
    {
        _items = OldDownloads.Find().ToDictionary(i => i.Path);
        return [.. _items.Values.Select(i => new Item(i.Path, Path.GetFileName(i.Path),
            string.Join(" · ", new[] { CareText.Size(i.Size), CareText.Format("{0:d}", i.Date), i.IsFolder ? CareText.Format(Strings.CleanFiles, i.Files.Count) : null }.OfType<string>()),
            i.IsFolder ? Icons.Folder : Icons.File, i.Size, null, () => DiskView.Reveal(i.Path)))];
    }

    protected override List<ActionRequest> Requests(IReadOnlyCollection<string> ids) => [.. ids.SelectMany(id => _items[id].Files).Select(f =>
        new ActionRequest(ActionKind.QuarantineChosen, f.Path, null, CareText.Format(Strings.DownAction, Path.GetFileName(f.Path)), Risk.Medium, Strings.ChosenSource))];
}

/// <summary>Dossiers de cache choisis par l'utilisateur, avec leur âge minimal.</summary>
public sealed class CustomFoldersView : ActionView
{
    private static readonly int[] Ages = [0, 7, 30, 90];

    public CustomFoldersView() : this(AxoTheme.Button(Strings.CustomAdd, Icons.Folder, accent: true)) { }

    private CustomFoldersView(Button add) : base(Strings.CustomTitle, Strings.CustomIntro, add)
    {
        add.Click += (_, _) => Run(AddAsync);
        Children.Add(AxoTheme.Scroll(List));
    }

    private async Task<string?> AddAsync()
    {
        var picked = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFolderPickerAsync(new() { Title = Strings.CustomAdd });
        if (picked.Count == 0 || picked[0].TryGetLocalPath()?.TrimEnd('\\') is not { } path) return null;
        if (CustomFolders.Refusal(path) is { } refusal) return refusal;
        var folders = CustomFolders.Read();
        if (!folders.Exists(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) CustomFolders.Save([.. folders, new(path, 30)]);
        return null;
    }

    protected override async Task LoadAsync()
    {
        var folders = await Task.Run(() => CustomFolders.Read().Select(f => (Folder: f, Files: CustomFolders.Scan(f))).ToList());
        List.Children.Clear();
        if (folders.Count == 0) List.Children.Add(AxoTheme.Empty(Icons.Folder, Strings.CustomNone, Strings.CustomNoneText));
        foreach (var (folder, files) in folders)
        {
            var age = new ComboBox { ItemsSource = Ages.Select(d => d == 0 ? Strings.CustomAnyAge : CareText.Format(Strings.CustomAge, d)).ToArray(), SelectedIndex = Array.IndexOf(Ages, folder.Days) };
            AutomationProperties.SetName(age, $"{Strings.CustomAgeName}{Strings.Colon}{folder.Path}");
            age.SelectionChanged += (_, _) => Run(() =>
            {
                CustomFolders.Save(CustomFolders.Read().Select(f => f.Path == folder.Path ? f with { Days = Ages[age.SelectedIndex] } : f));
                return Task.FromResult<string?>(null);
            });
            var clean = Action(Strings.CustomClean, folder.Path, () => Run(() => ApplyAsync([.. files.Select(f =>
                    new ActionRequest(ActionKind.QuarantineChosen, f.Path, null, CareText.Format(Strings.DownAction, Path.GetFileName(f.Path)), Risk.Medium, Strings.ChosenSource))],
                admin: false, CareText.Format(Strings.CustomConfirm, files.Count, CareText.Size(files.Sum(f => f.Size)), folder.Path))));
            clean.IsEnabled = files.Count > 0;
            List.Children.Add(Row(Icons.Folder, "AxoAccent", folder.Path, CareText.Format(Strings.CustomFiles, files.Count, CareText.Size(files.Sum(f => f.Size))), age, clean,
                Action(Strings.CustomForget, folder.Path, () => Run(() =>
                {
                    CustomFolders.Save(CustomFolders.Read().Where(f => f.Path != folder.Path));
                    return Task.FromResult<string?>(null);
                }))));
        }
    }
}

/// <summary>Applications livrées avec Windows, retirées pour ce compte. Le Store permet de les remettre.</summary>
public sealed class StoreAppsView() : PickView(new(Strings.AppsTitle, Strings.AppsIntro, Strings.AppsReady, Strings.AppsFound, Strings.AppsNone, Strings.AppsNoneText, Strings.AppsRun, Strings.AppsConfirm))
{
    protected override List<Item> Find() => [.. StoreApps.Read().Select(a => new Item(a.Family, AppName(a.Id), a.Family[..a.Family.IndexOf('_')], Icons.App, 0, null, () => Open(a.StorePage), Strings.AppsStore))
        .OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase)];

    private static string AppName(string id) => CareText.Get("App_" + id);

    protected override List<ActionRequest> Requests(IReadOnlyCollection<string> ids) => [.. ids.Select(f =>
        new ActionRequest(ActionKind.RemoveStoreApp, f, null, CareText.Format(Strings.AppsAction, AppName(new StoreApp(f, "").Id)), Risk.Medium, StoreApps.Source))];
}
