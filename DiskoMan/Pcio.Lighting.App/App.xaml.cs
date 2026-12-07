using System.Windows;

namespace Pcio.Lighting.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var player = new Views.ShowPlayerWindow();
        MainWindow = player;
        player.Show();
    }
}
