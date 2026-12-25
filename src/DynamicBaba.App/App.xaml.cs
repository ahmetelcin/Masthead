using System.Windows;
using DynamicBaba.App.Island;
using DynamicBaba.Core.State;

namespace DynamicBaba.App;

public partial class App : Application
{
    private Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _singleInstance = new Mutex(initiallyOwned: true, @"Local\DynamicBaba", out bool first);
        if (!first)
        {
            Shutdown();
            return;
        }

        var state = new IslandStateMachine(new ContentOrder([]));
        _ = new IslandController(state, new IslandWindow());
    }
}
