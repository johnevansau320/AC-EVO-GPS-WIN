using System.Windows;

namespace AcEvoGps.App;

public static class Program
{
    // AcEvoGps.exe [--topmost] [--config file.json] [--mapdata acevo-mapdata-<version>.zip]
    [STAThread]
    public static int Main(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--config") AppSettings.PathOverride = args[i + 1];
        var cfg = AppSettings.Load();
        Units.Choice = cfg.UnitSystem;
        if (args.Contains("--topmost")) cfg.Topmost = true;
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "--mapdata")
                try { new MapStore(AppSettings.DataDir).Install(args[i + 1]); }
                catch (InvalidDataException e) { MessageBox.Show(e.Message, "AC EVO GPS - map data not installed"); }
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.DispatcherUnhandledException += (_, e) =>
        {
            MessageBox.Show(e.Exception.ToString(), "AC EVO GPS - unexpected error");
            e.Handled = true;
        };
        return app.Run(new MainWindow(cfg));
    }
}
