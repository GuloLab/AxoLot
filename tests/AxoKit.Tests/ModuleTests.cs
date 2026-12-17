using AxoKit.Care;
using AxoKit.Pulse;
using AxoKit.UI;
using Xunit;

namespace AxoKit.Tests;

public class ModuleTests
{
    [Fact]
    public void Modules_chargent_leur_nom_depuis_les_ressources()
    {
        Assert.Equal("Maintenance", CareModule.Create().Name);
        Assert.Equal("Monitoring", PulseModule.Create().Name);
        Assert.False(string.IsNullOrWhiteSpace(Strings.HomeTitle));
    }
}
