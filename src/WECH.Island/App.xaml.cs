using System;
using System.Threading;
using System.Windows;
namespace WechIsland;
public partial class App : Application
{
    private Mutex? instance;
    protected override void OnStartup(StartupEventArgs e)
    {
        instance = new Mutex(true, @"Local\WECH.ISLAND.Singleton", out bool first);
        if (!first) { MessageBox.Show("Music island is already running. Open it from the tray.", "Music Island"); Shutdown(); return; }
        base.OnStartup(e);
    }
    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose(); base.OnExit(e);
    }
}
