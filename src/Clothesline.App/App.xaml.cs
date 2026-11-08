using System.Windows;

namespace Clothesline.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--smoke-exit"))
        {
            ExitSmokeTest();
            return;
        }

        // Full startup (tray, listener, storage) is wired in subsequent slices.
    }

    private void ExitSmokeTest()
    {
        Shutdown(0);
    }
}
