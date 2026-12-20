global using System.IO;
global using System.Windows;
global using System.Windows.Controls;
using System.Globalization;

namespace FramePilot;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Lang.English = MainWindow.ReadEnglish(MainWindow.Storage, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(Lang.T("ru-RU", "en-US"));
        var app = new Application();
        if (args is ["--check"])
        {
            var preview = new MainWindow();
            preview.Surface.Measure(new Size(940, 680));
            preview.Surface.Arrange(new Rect(0, 0, 940, 680));
            preview.Close();
            return;
        }
        using var mutex = new Mutex(true, @"Local\FramePilot-CS2-7BFCEDA4", out bool first);
        if (!first) { MessageBox.Show(Lang.T("FramePilot уже открыт.", "FramePilot is already running.")); return; }
        app.Run(new MainWindow());
    }
}