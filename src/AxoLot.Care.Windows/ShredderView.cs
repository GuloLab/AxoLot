using Avalonia.Controls;
using Avalonia.Platform.Storage;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Fichiers choisis un par un, jamais un dossier entier. Chacun dit si l'écrasement est fiable sur son disque.</summary>
public sealed class ShredderView : ActionView
{
    private const int MaxNames = 15; // dans la demande d'accord

    private readonly Button _shred = AxoTheme.Button(Strings.ShredRun, Icons.Trash, accent: true);
    private readonly CheckBox _sure = new() { Content = Strings.ShredSure };
    private readonly List<(string Path, DiskKind Disk)> _files = [];

    public ShredderView() : this(AxoTheme.Button(Strings.ShredChoose, Icons.File)) { }

    private ShredderView(Button choose) : base(Strings.ShredTitle, Strings.ShredIntro, choose)
    {
        choose.Click += (_, _) => Run(ChooseAsync);
        _shred.Click += (_, _) => Run(ShredAsync);
        _sure.IsCheckedChanged += (_, _) => _shred.IsEnabled = _sure.IsChecked == true;
        Children.Add(AxoTheme.Scroll(List));
    }

    private async Task<string?> ChooseAsync()
    {
        var picked = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new() { Title = Strings.ShredChoose, AllowMultiple = true });
        foreach (var path in picked.Select(f => f.TryGetLocalPath()).OfType<string>())
            if (!_files.Exists(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) _files.Add((path, await Task.Run(() => Shredder.Disk(path))));
        return null;
    }

    protected override Task LoadAsync()
    {
        List.Children.Clear();
        (_sure.IsChecked, _shred.IsEnabled) = (false, false); // à redire à chaque fois
        List.Children.Add(Row(Icons.Info, "AxoStatusPartial", Strings.ShredLimits, Strings.ShredLimitsText));
        if (_files.Count == 0)
        {
            List.Children.Add(AxoTheme.Empty(Icons.File, Strings.ShredEmpty, Strings.ShredEmptyText));
            return Task.CompletedTask;
        }
        foreach (var file in _files.ToList())
        {
            var (text, color) = file.Disk switch
            {
                DiskKind.HardDisk => (Strings.ShredHardDisk, "AxoStatusReversible"),
                DiskKind.Flash => (Strings.ShredFlash, "AxoStatusPartial"),
                _ => (Strings.ShredUnknown, "AxoStatusPartial"),
            };
            List.Children.Add(Row(Icons.File, color, Path.GetFileName(file.Path), file.Path, AxoTheme.Badge(text, color), Action(Strings.ShredRemove, file.Path, () =>
            {
                _files.Remove(file);
                Run();
            })));
        }
        List.Children.Add(_sure);
        List.Children.Add(_shred);
        return Task.CompletedTask;
    }

    private async Task<string?> ShredAsync()
    {
        string? message = null;
        var names = string.Join("\n", _files.Take(MaxNames).Select(f => "• " + f.Path)) + (_files.Count > MaxNames ? "\n…" : "");
        var unsure = _files.Exists(f => f.Disk != DiskKind.HardDisk) ? "\n\n" + Strings.ShredConfirmFlash : "";
        var results = await ApplyAsync([.. _files.Select(f => new ActionRequest(ActionKind.ShredFile, f.Path, null, CareText.Format(Strings.ShredAction, Path.GetFileName(f.Path)), Risk.High, Shredder.Source))],
            admin: false, CareText.Format(Strings.ShredConfirm, _files.Count, names) + unsure, text => message = text);
        var done = Done(results, ActionState.Verified);
        _files.RemoveAll(f => done.Contains(f.Path));
        return message;
    }
}
