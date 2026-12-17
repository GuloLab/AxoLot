using AxoKit.UI;

namespace AxoKit.Care;

public static class HistoryModule
{
    public static Module Create() => new(Strings.History, () => new HistoryView());
}
