using Avalonia;
using Avalonia.Controls;
using AxoKit.UI;

namespace AxoKit.Care;

public static class CareModule
{
    public static Module Create() => new(Strings.Care, () => new TabControl
    {
        Margin = new Thickness(12, 8, 12, 0),
        ItemsSource = new[]
        {
            Tab(Strings.CleanTab, new CleaningView()),
            Tab(Strings.StartupTab, new StartupView()),
            Tab(Strings.DiskTab, new DiskView()),
        },
    });

    private static TabItem Tab(string title, Control view) => new() { Header = title, FontSize = 16, MinHeight = 36, Content = view };
}
