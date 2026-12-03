using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using IconLibraryManager.Config;
using IconLibraryManager.Services;
using IconLibraryManager.Views;

namespace IconLibraryManager;

public partial class App : Application
{
    private ResourceDictionary? _theme;
    private Mutex? _mutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length == 2 && e.Args[0] == "--selftest")
        {
            Shutdown(SelfTest.Run(e.Args[1]));
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Errore", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        try
        {
            var folder = Path.GetDirectoryName(Environment.ProcessPath)!;
            var dataRoot = Path.Combine(folder, "Data");
            var id = CatalogService.Hash(System.Text.Encoding.UTF8.GetBytes(dataRoot.ToLowerInvariant()));
            _mutex = new Mutex(true, "IconLibraryManager-" + id, out bool first);
            if (!first)
            {
                MessageBox.Show("Il programma è già aperto.", "Icon Library Manager");
                Shutdown();
                return;
            }

            var catalog = new CatalogService(dataRoot);
            var settings = new SettingsStore(dataRoot);
            ApplyTheme(settings.Load().DarkTheme);
            MainWindow = new MainWindow(catalog, settings);
            MainWindow.Show();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("Impossibile usare la cartella del programma. Spostalo in una cartella in cui puoi scrivere.\n\n" + ex.Message,
                "Icon Library Manager", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    public void ApplyTheme(bool dark)
    {
        ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
        if (_theme is not null) Resources.MergedDictionaries.Remove(_theme);
        _theme = new ResourceDictionary { Source = new Uri($"Themes/{(dark ? "Dark" : "Light")}.xaml", UriKind.Relative) };
        Resources.MergedDictionaries.Add(_theme);
    }
}
