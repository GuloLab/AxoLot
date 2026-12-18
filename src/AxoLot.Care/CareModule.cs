using AxoLot.Core;

namespace AxoLot.Care;

public static class CareModule
{
    private static CarePlatform? _platform;

    /// <summary>À fixer par le programme avant d'ouvrir la fenêtre.</summary>
    public static CarePlatform Platform
    {
        get => _platform ?? throw new InvalidOperationException("CareModule.Platform");
        set => _platform = value;
    }
}
