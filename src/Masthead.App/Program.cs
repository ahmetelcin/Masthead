using Masthead.App.Platform;

namespace Masthead.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Arayüz kitaplıkları yüklenmeden; bekçi ada kadar bellek tutmasın.
        if (Guard.TryRun(args))
            return;
        App.Main();
    }
}
