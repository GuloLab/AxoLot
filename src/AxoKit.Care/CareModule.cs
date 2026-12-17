using AxoKit.UI;

namespace AxoKit.Care;

public static class CareModule
{
    public static Module Create() =>
        new(Strings.Care, () => new PlaceholderView("AxoCare", Strings.CareText));
}
