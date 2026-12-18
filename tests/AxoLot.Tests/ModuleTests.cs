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
        Assert.Equal("Maintenance", CareWindows.Pages[0].Group);
        Assert.Equal("Monitoring", PulseModule.Pages[0].Group);
        Assert.False(string.IsNullOrWhiteSpace(Strings.HomeTitle));
    }
}
