using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using IconLibraryManager.Config;
using IconLibraryManager.Models;
using IconLibraryManager.Services;
using IconLibraryManager.ViewModels;
using Microsoft.Win32;

namespace IconLibraryManager.Views;

public partial class MainWindow : Window
{
    private const string ImageFilter = "Immagini (*.ico;*.png;*.svg)|*.ico;*.png;*.svg";
    private readonly CatalogService _catalog;
    private readonly IconImporter _importer;
    private readonly SettingsStore _settings;
    private readonly MainViewModel _vm;
    private bool _busy;

    public MainWindow(CatalogService catalog, SettingsStore settings)
    {
        InitializeComponent();
        _catalog = catalog;
        _settings = settings;
        _importer = new IconImporter(catalog, new IconConverter());
        _vm = new MainViewModel(catalog);
        DataContext = _vm;
        DarkCheck.IsChecked = settings.Load().DarkTheme;
        DataPathText.Text = "Dati salvati in: " + catalog.DataRoot;
        _vm.Reload();
        Loaded += (_, _) =>
        {
            if (_catalog.LoadWarnings.Count > 0) Info(string.Join("\n", _catalog.LoadWarnings));
        };
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = _busy;
        base.OnClosing(e);
    }

    /// <summary>Esegue un'operazione in background bloccando l'interfaccia fino al termine.</summary>
    private async Task<bool> RunAsync(string status, Action work, Func<Guid?>? select = null)
    {
        if (_busy) return false;
        _busy = true;
        Tabs.IsEnabled = false;
        StatusText.Text = status;
        Mouse.OverrideCursor = Cursors.Wait;
        bool ok = false;
        try
        {
            await Task.Run(work);
            ok = true;
        }
        catch (Exception ex)
        {
            Mouse.OverrideCursor = null;
            MessageBox.Show(this, ex.Message, "Operazione non riuscita", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
            _busy = false;
            Tabs.IsEnabled = true;
            StatusText.Text = ok ? "Operazione completata" : "Pronto";
            _vm.Reload(select?.Invoke());
        }
        return ok;
    }

    private void Info(string text) => MessageBox.Show(this, text, "Icon Library Manager");

    private bool Confirm(string text) =>
        MessageBox.Show(this, text, "Conferma", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    private IconLibrary? Current()
    {
        if (_vm.SelectedLibrary is null) Info("Prima crea o seleziona una libreria.");
        return _vm.SelectedLibrary;
    }

    private async void NewLibrary_Click(object sender, RoutedEventArgs e)
    {
        var d = new InputDialog(this, "Nuova libreria", "", "");
        if (d.ShowDialog() != true) return;
        string name = d.EnteredName, description = d.EnteredDescription;
        Guid? id = null;
        await RunAsync("Creazione…", () => id = _catalog.Create(name, description).Id, () => id);
    }

    private async void EditLibrary_Click(object sender, RoutedEventArgs e)
    {
        if (Current() is not { } library) return;
        var d = new InputDialog(this, "Modifica libreria", library.Name, library.Description);
        if (d.ShowDialog() != true) return;
        string name = d.EnteredName, description = d.EnteredDescription;
        await RunAsync("Salvataggio…", () => _catalog.Rename(library, name, description));
    }

    private async void Primary_Click(object sender, RoutedEventArgs e)
    {
        if (Current() is { } library) await RunAsync("Salvataggio…", () => _catalog.SetPrimary(library));
    }

    private async void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (Current() is not { } library) return;
        Guid? id = null;
        await RunAsync("Duplicazione…", () => id = _catalog.Duplicate(library).Id, () => id);
    }

    private async void DeleteLibrary_Click(object sender, RoutedEventArgs e)
    {
        if (Current() is not { } library) return;
        if (!Confirm($"Eliminare la libreria \"{library.Name}\"?\nPotrai recuperarla dalla sezione Backup.")) return;
        await RunAsync("Eliminazione…", () => _catalog.Delete(library));
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (Current() is not { } library) return;
        var safe = string.Concat(library.Name.Split(Path.GetInvalidFileNameChars()));
        var d = new SaveFileDialog { Filter = "Libreria di icone (*.icl)|*.icl", FileName = safe + ".icl" };
        if (d.ShowDialog(this) != true) return;
        var path = d.FileName;
        await RunAsync("Esportazione…", () => _catalog.Export(library, path));
    }

    private async void ImportLibrary_Click(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "Librerie di icone (*.icl;*.dll)|*.icl;*.dll" };
        if (d.ShowDialog(this) == true) await ImportLibraryAsync(d.FileName);
    }

    private async Task ImportLibraryAsync(string path)
    {
        Guid? id = null;
        await RunAsync("Importazione libreria…", () => id = _catalog.ImportLibrary(path).Id, () => id);
    }

    private async void ImportFiles_Click(object sender, RoutedEventArgs e)
    {
        if (Current() is null) return;
        var d = new OpenFileDialog { Filter = ImageFilter, Multiselect = true };
        if (d.ShowDialog(this) == true) await ImportAsync(d.FileNames);
    }

    private async void ImportFolder_Click(object sender, RoutedEventArgs e)
    {
        if (Current() is null) return;
        var d = new OpenFolderDialog();
        if (d.ShowDialog(this) == true) await ImportAsync(new[] { d.FolderName });
    }

    private async Task ImportAsync(string[] paths)
    {
        if (Current() is not { } library) return;
        ImportReport? report = null;
        if (await RunAsync("Importazione in corso…", () => report = _importer.Import(library, paths)))
            Info(report!.ToText());
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = _busy ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (_busy || e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        e.Handled = true;
        if (paths.Length == 1 && paths[0].EndsWith(".icl", StringComparison.OrdinalIgnoreCase))
            await ImportLibraryAsync(paths[0]);
        else await ImportAsync(paths);
    }

    private void Icons_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IconList.SelectedItems.Count != 1 || IconList.SelectedItem is not IconViewModel icon)
        {
            DetailsText.Text = IconList.SelectedItems.Count > 1 ? $"{IconList.SelectedItems.Count} icone selezionate." : "Seleziona un'icona.";
            SizeList.ItemsSource = null;
            return;
        }
        var x = icon.Entry;
        DetailsText.Text =
            $"{x.DisplayName}\n\nIndice in Windows: {x.IconIndex}\nID risorsa: {x.ResourceId}\nID univoco: {x.Id}\n" +
            $"Nome originale: {x.OriginalName}\nFormato: {x.Format}\nDimensioni originali: {x.DimensionsText}\n" +
            $"Dimensione file: {x.FileSize / 1024.0:N1} KB\nTrasparenza: {(x.HasTransparency ? "sì" : "no")}\n" +
            $"Risoluzioni: {x.ResolutionsText}\nImportata: {x.ImportedAt:dd/MM/yyyy HH:mm}\nFile convertito: {x.ConvertedPath}";
        SizeList.ItemsSource = icon.Sizes();
    }

    private IconViewModel? SingleIcon()
    {
        if (IconList.SelectedItems.Count == 1) return IconList.SelectedItem as IconViewModel;
        Info("Seleziona una sola icona.");
        return null;
    }

    private async void RenameIcon_Click(object sender, RoutedEventArgs e)
    {
        if (Current() is not { } library || SingleIcon() is not { } icon) return;
        var d = new InputDialog(this, "Rinomina icona", icon.Name, null);
        if (d.ShowDialog() != true) return;
        var name = d.EnteredName;
        await RunAsync("Salvataggio…", () => _catalog.RenameIcon(library, icon.Entry, name));
    }

    private async void Replace_Click(object sender, RoutedEventArgs e)
    {
        if (Current() is not { } library || SingleIcon() is not { } icon) return;
        var d = new OpenFileDialog { Filter = ImageFilter };
        if (d.ShowDialog(this) != true) return;
        var path = d.FileName;
        await RunAsync("Sostituzione…", () => _importer.Replace(library, icon.Entry, path));
    }

    private async void DeleteIcons_Click(object sender, RoutedEventArgs e) => await DeleteSelectedAsync();

    private async void Icons_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) await DeleteSelectedAsync();
    }

    private async Task DeleteSelectedAsync()
    {
        if (Current() is not { } library) return;
        var entries = IconList.SelectedItems.Cast<IconViewModel>().Select(i => i.Entry).ToList();
        if (entries.Count == 0 || !Confirm($"Eliminare {entries.Count} icone? Gli originali restano conservati.")) return;
        await RunAsync("Eliminazione…", () => _catalog.DeleteIcons(library, entries));
    }

    private async void CreateBackup_Click(object sender, RoutedEventArgs e)
    {
        if (Current() is { } library) await RunAsync("Backup…", () => _catalog.Backup(library, "manuale"));
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (BackupList.SelectedItem is not BackupInfo backup) { Info("Seleziona un backup."); return; }
        if (!Confirm($"Ripristinare \"{backup.LibraryName}\" al {backup.CreatedAt:dd/MM/yyyy HH:mm}?")) return;
        Guid? id = null;
        await RunAsync("Ripristino…", () => id = _catalog.Restore(backup).Id, () => id);
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        bool dark = DarkCheck.IsChecked == true;
        ((App)Application.Current).ApplyTheme(dark);
        _settings.Save(new AppSettings { DarkTheme = dark });
    }

    private void OpenData_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(_catalog.DataRoot) { UseShellExecute = true });
}
