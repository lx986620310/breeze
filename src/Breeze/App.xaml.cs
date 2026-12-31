using System.IO;
using System.Windows;
using Breeze.Models;
using Breeze.Services;
using Breeze.ViewModels;
using Microsoft.Win32;

namespace Breeze;

public partial class App : Application
{
    private static ResourceDictionary? _activeTheme;
    private bool _handlingException;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            if (_handlingException) { args.Handled = true; return; }
            _handlingException = true;
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Breeze");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "error.log"),
                    $"[{DateTimeOffset.Now:u}] {args.Exception}\n");
            }
            catch { }

            try
            {
                MessageBox.Show($"Breeze 遇到问题并已安全释放风扇控制：\n{args.Exception.Message}",
                    "Breeze", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch { }

            args.Handled = true;
            Shutdown();
        };

        var vm = new MainViewModel();
        var window = new MainWindow(vm);
        MainWindow = window;
        window.Show();
    }

    public static void ApplyTheme(Breeze.Models.ThemeMode mode)
    {
        bool dark = mode == Breeze.Models.ThemeMode.Dark ||
                    (mode == Breeze.Models.ThemeMode.System && IsSystemDark());
        string source = dark ? "Themes/Dark.xaml" : "Themes/Light.xaml";

        if (_activeTheme is not null)
            Current.Resources.MergedDictionaries.Remove(_activeTheme);

        _activeTheme = new ResourceDictionary { Source = new Uri(source, UriKind.Relative) };
        Current.Resources.MergedDictionaries.Insert(0, _activeTheme);
    }

    private static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch { return false; }
    }
}
