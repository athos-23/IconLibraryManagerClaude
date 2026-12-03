using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IconLibraryManager.Models;

namespace IconLibraryManager.Services;

public interface IIconConverter
{
    ConversionResult Convert(byte[] data, string extension);
}

/// <summary>Importazione di file e cartelle, con controllo di duplicati e file non validi.</summary>
public sealed class IconImporter
{
    private const long MaxFileSize = 50 * 1024 * 1024;
    private static readonly string[] Extensions = { ".ico", ".png", ".svg" };
    private readonly CatalogService _catalog;
    private readonly IIconConverter _converter;

    public IconImporter(CatalogService catalog, IIconConverter converter)
    {
        _catalog = catalog;
        _converter = converter;
    }

    public static bool IsSupported(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    private static IEnumerable<string> Expand(IEnumerable<string> paths)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
                foreach (var f in Directory.EnumerateFiles(p, "*", options).Where(IsSupported).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                    yield return f;
            else yield return p;
        }
    }

    public ImportReport Import(IconLibrary library, IEnumerable<string> paths)
    {
        int imported = 0;
        bool backedUp = false;
        var duplicates = new List<string>();
        var errors = new List<string>();
        var hashes = library.Icons.Select(i => i.Sha256).ToHashSet();

        foreach (var path in Expand(paths))
        {
            try
            {
                var (data, result) = Load(path);
                var hash = CatalogService.Hash(data);
                if (hashes.Contains(hash)) { duplicates.Add(Path.GetFileName(path)); continue; }
                if (library.NextResourceId > IconLibraryBuilder.MaxIcons) throw new InvalidOperationException("Libreria piena.");
                if (!backedUp) { _catalog.Backup(library); backedUp = true; }

                var entry = new IconEntry { ResourceId = library.NextResourceId };
                _catalog.Store(library, entry, path, data, result);
                library.NextResourceId++;
                library.Icons.Add(entry);
                _catalog.Save(library);
                hashes.Add(hash);
                imported++;
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(path)}: {ex.Message}");
            }
        }
        if (imported > 0) _catalog.Rebuild(library);
        return new ImportReport(imported, duplicates, errors);
    }

    /// <summary>Sostituisce l'immagine mantenendo ID, posizione e nome visualizzato.</summary>
    public void Replace(IconLibrary library, IconEntry entry, string path)
    {
        var (data, result) = Load(path);
        _catalog.Backup(library);
        _catalog.Store(library, entry, path, data, result);
        _catalog.Save(library);
        _catalog.Rebuild(library);
    }

    private (byte[], ConversionResult) Load(string path)
    {
        if (!IsSupported(path)) throw new InvalidDataException("Formato non accettato (solo ICO, PNG, SVG).");
        var info = new FileInfo(path);
        if (info.Length == 0 || info.Length > MaxFileSize) throw new InvalidDataException("File vuoto o più grande di 50 MB.");
        var data = File.ReadAllBytes(path);
        return (data, _converter.Convert(data, Path.GetExtension(path).ToLowerInvariant()));
    }
}
