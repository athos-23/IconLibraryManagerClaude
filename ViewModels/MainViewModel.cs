using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using IconLibraryManager.Models;
using IconLibraryManager.Services;

namespace IconLibraryManager.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly CatalogService _catalog;
    private List<IconViewModel> _all = new();
    private List<IconLibrary> _libraries = new();
    private IconLibrary? _selected;
    private string _search = "";
    private string _format = "Tutti";
    private string _sort = "Posizione";

    public MainViewModel(CatalogService catalog) => _catalog = catalog;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string[] Formats { get; } = { "Tutti", "ICO", "PNG", "SVG" };
    public string[] Sorts { get; } = { "Posizione", "Nome", "Data (recenti)", "Dimensione file" };
    public List<IconLibrary> Libraries => _libraries;
    public List<BackupInfo> Backups { get; private set; } = new();
    public List<IconViewModel> Icons { get; private set; } = new();

    public IconLibrary? SelectedLibrary
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value)) return;
            _selected = value;
            Changed();
            Changed(nameof(Summary));
            LoadIcons();
        }
    }

    public string Search { get => _search; set { _search = value; Filter(); } }
    public string Format { get => _format; set { _format = value; Filter(); } }
    public string Sort { get => _sort; set { _sort = value; Filter(); } }

    public string Summary =>
        $"Librerie: {_libraries.Count}   ·   Icone totali: {_libraries.Sum(l => l.Icons.Count)}\n" +
        (_selected is null ? "Crea una libreria per iniziare." : $"Libreria attiva: {_selected.Name} ({_selected.Icons.Count} icone)");

    public void Reload(Guid? select = null)
    {
        var id = select ?? _selected?.Id;
        _libraries = _catalog.LoadAll();
        var target = _libraries.FirstOrDefault(l => l.Id == id) ?? _libraries.FirstOrDefault();
        Backups = _catalog.Backups.List();
        // Aggiornando l'elenco i controlli possono azzerare la selezione: la si assegna dopo.
        Changed(nameof(Libraries));
        _selected = target;
        Changed(nameof(SelectedLibrary));
        Changed(nameof(Backups));
        Changed(nameof(Summary));
        LoadIcons();
    }

    private void LoadIcons()
    {
        var library = _selected;
        _all = library is null
            ? new List<IconViewModel>()
            : library.Icons.Select(e => new IconViewModel(e, _catalog.FullPath(library, e.ConvertedPath))).ToList();
        Filter();
    }

    private void Filter()
    {
        var query = _all.Where(i =>
            (_format == "Tutti" || i.Entry.Format == _format) &&
            (i.Name.Contains(_search, StringComparison.CurrentCultureIgnoreCase) ||
             i.Entry.OriginalName.Contains(_search, StringComparison.CurrentCultureIgnoreCase)));
        Icons = (_sort switch
        {
            "Nome" => query.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase),
            "Data (recenti)" => query.OrderByDescending(i => i.Entry.ImportedAt),
            "Dimensione file" => query.OrderByDescending(i => i.Entry.FileSize),
            _ => query.OrderBy(i => i.Entry.ResourceId)
        }).ToList();
        Changed(nameof(Icons));
    }

    private void Changed([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
