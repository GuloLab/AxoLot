using AxoLot.Care;
using AxoLot.Pulse;
using AxoLot.UI;
using Xunit;

namespace AxoLot.Tests;

public class ModuleTests
{
    [Fact]
    public void Modules_chargent_leur_nom_depuis_les_ressources()
    {
        Assert.Equal("Nettoyer", CareWindows.Pages[0].Menu!.Name);
        Assert.Equal("Monitoring", PulseModule.Pages[0].Menu!.Name);
        Assert.False(string.IsNullOrWhiteSpace(Strings.HomeTitle));
        // Deux écrans du même nom se remplaceraient dans la barre latérale.
        string[] names = [.. CareWindows.Pages.Concat(PulseModule.Pages).Concat(PulseModule.Settings()).Append(ScheduleSettings.Page).Select(p => p.Name)];
        Assert.Equal(names, names.Distinct());
    }
}
