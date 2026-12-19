using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>État de sécurité en lecture seule : AxoLot montre et renvoie vers Windows, il ne change rien ici.</summary>
public sealed class SecurityView : ActionView
{
    public SecurityView() : this(AxoTheme.Button(Strings.Refresh, Icons.Refresh)) { }

    private SecurityView(Button refresh) : base(new ScreenTitle(Strings.SecurityTab, Strings.SecurityTitle), Strings.SecurityIntro, refresh)
    {
        refresh.Click += (_, _) => Run();
        Children.Add(AxoTheme.Scroll(new StackPanel { Spacing = 8, Children = { List, new RepairView(null, Strings.VirusIntro, RepairTool.VirusScan) } }));
    }

    protected override async Task LoadAsync()
    {
        var items = await Task.Run(SecurityStatus.Read);
        List.Children.Clear();
        foreach (var item in items)
        {
            var (icon, color, state) = item.State switch
            {
                SecurityState.Good => (Icons.Ok, "AxoStatusReversible", Strings.SecurityGood),
                SecurityState.Bad => (Icons.Warning, "AxoStatusPartial", Strings.SecurityBad),
                _ => (Icons.Unknown, "AxoTextSecondary", Strings.SecurityUnknown),
            };
            var page = item.Id switch
            {
                "Antivirus" or "Definitions" => "windowsdefender://threat",
                "Firewall" => "windowsdefender://network",
                "SecureBoot" => "windowsdefender://devicesecurity",
                "Encryption" => "ms-settings:deviceencryption",
                "Support" or "Updates" or "Restart" => "ms-settings:windowsupdate",
                _ => null,
            };
            Control[] right = page is null ? [AxoTheme.Badge(state, color)] : [AxoTheme.Badge(state, color), Action(Strings.SecurityOpen, Title(item), () => Open(page))];
            List.Children.Add(Row(icon, color, Title(item), Text(item), right));
        }
    }

    public static string Title(SecurityItem item) => CareText.Get("Security" + item.Id);

    public static string Text(SecurityItem item)
    {
        var text = Strings.ResourceManager.GetString($"Security{item.Id}{item.State}");
        var result = CareText.Format(text ?? Strings.SecurityUnknownText, item.Value ?? "");
        return item is { Id: "Support", State: SecurityState.Bad } && WindowsSupport.Current().IsWindows10
            ? result + " " + CareText.Format(Strings.CheckWindowsExtended, WindowsSupport.ExtendedEnd.ToDateTime(default)) : result;
    }
}

/// <summary>Réglages de confidentialité documentés par Microsoft, chacun réversible.</summary>
public sealed class PrivacyView : ActionView
{
    private readonly IReadOnlyList<PrivacySetting> _settings;

    /// <param name="settings">Confidentialité ou durcissement.</param>
    public PrivacyView(ScreenTitle title, string intro, IReadOnlyList<PrivacySetting> settings) : base(title, intro)
    {
        _settings = settings;
        Children.Add(AxoTheme.Scroll(List));
    }

    protected override async Task LoadAsync()
    {
        var states = await Task.Run(() => _settings.Select(s => (Setting: s, Private: s.IsPrivate())).OrderBy(s => s.Setting.Admin).ToList());
        List.Children.Clear();
        foreach (var group in states.GroupBy(s => s.Setting.Admin))
        {
            List.Children.Add(Section(group.Key ? Strings.PrivacyComputer : Strings.PrivacyUser));
            foreach (var (setting, isPrivate) in group)
            {
                var title = CareText.Get("Privacy" + setting.Id);
                var text = CareText.Get($"Privacy{setting.Id}Text");
                var description = CareText.Format(isPrivate ? Strings.PrivacyOff : Strings.PrivacyOn, title);
                var toggle = new ToggleSwitch { IsChecked = isPrivate };
                AutomationProperties.SetName(toggle, title);
                toggle.IsCheckedChanged += (_, _) => Run(() => ApplyAsync([.. setting.Set(!isPrivate, description)], setting.Admin,
                    description + "\n" + (isPrivate ? Strings.PrivacyLost + "\n" : "") + text + (setting.Admin && !isPrivate ? "\n" + Strings.PrivacyManaged : "")));
                List.Children.Add(Row(Icons.Private, isPrivate ? "AxoAccent" : "AxoTextSecondary", title, isPrivate ? text : Strings.PrivacyEffect + "\n" + text,
                    isPrivate ? AxoTheme.Badge(Strings.PrivacyOnBadge, "AxoStatusReversible") : AxoTheme.Badge(Strings.PrivacyOffBadge), toggle));
            }
        }
    }
}
