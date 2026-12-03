using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using IconLibraryManager.Models;

namespace IconLibraryManager.Services;

/// <summary>Gestisce librerie e cataloghi JSON. Ogni modifica è preceduta da un backup.</summary>
public sealed class CatalogService
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _librariesRoot;
    public string DataRoot { get; }
    public BackupService Backups { get; }
    public List<string> LoadWarnings { get; } = new();

    public CatalogService(string dataRoot)
    {
        DataRoot = dataRoot;
        _librariesRoot = Path.Combine(dataRoot, "Libraries");
        Directory.CreateDirectory(_librariesRoot);
        Backups = new BackupService(dataRoot);
    }

    public string LibraryDir(IconLibrary l) => Path.Combine(_librariesRoot, l.Id.ToString("N"));
    public string IclPath(IconLibrary l) => Path.Combine(LibraryDir(l), "library.icl");
    public string FullPath(IconLibrary l, string relative) => Path.Combine(LibraryDir(l), relative);

    public List<IconLibrary> LoadAll()
    {
        LoadWarnings.Clear();
        var list = new List<IconLibrary>();
        foreach (var dir in Directory.GetDirectories(_librariesRoot))
        {
            var catalog = Path.Combine(dir, "catalog.json");
            if (!File.Exists(catalog)) continue;
            try
            {
                var l = JsonSerializer.Deserialize<IconLibrary>(File.ReadAllText(catalog));
                if (l is not null && l.Id.ToString("N") == Path.GetFileName(dir)) list.Add(l);
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                LoadWarnings.Add($"Catalogo non leggibile in {dir}: {ex.Message}");
            }
        }
        return list.OrderByDescending(l => l.IsPrimary).ThenBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public IconLibrary Create(string name, string description)
    {
        var l = new IconLibrary { Name = Required(name), Description = description, IsPrimary = !LoadAll().Any(x => x.IsPrimary) };
        Directory.CreateDirectory(LibraryDir(l));
        Save(l);
        return l;
    }

    public void Rename(IconLibrary l, string name, string description)
    {
        var valid = Required(name);
        Backup(l);
        l.Name = valid;
        l.Description = description;
        Save(l);
    }

    public void SetPrimary(IconLibrary target)
    {
        foreach (var l in LoadAll())
        {
            bool primary = l.Id == target.Id;
            if (l.IsPrimary == primary) continue;
            Backup(l);
            l.IsPrimary = primary;
            Save(l);
        }
        target.IsPrimary = true;
    }

    public void Delete(IconLibrary l)
    {
        Backups.Create(LibraryDir(l), l.Id, "eliminazione");
        Directory.Delete(LibraryDir(l), true);
    }

    public IconLibrary Duplicate(IconLibrary source)
    {
        var copy = JsonSerializer.Deserialize<IconLibrary>(JsonSerializer.Serialize(source))!;
        copy.Id = Guid.NewGuid();
        copy.Name = source.Name + " (copia)";
        copy.IsPrimary = false;
        copy.CreatedAt = DateTime.Now;
        CopyDirectory(LibraryDir(source), LibraryDir(copy));
        Save(copy);
        return copy;
    }

    public void Export(IconLibrary l, string destination)
    {
        Rebuild(l);
        File.Copy(IclPath(l), destination, true);
    }

    public IconLibrary ImportLibrary(string path)
    {
        var groups = IclReader.Read(File.ReadAllBytes(path));
        if (groups.Count > IconLibraryBuilder.MaxIcons) throw new InvalidDataException("Libreria troppo grande.");
        var l = Create(Path.GetFileNameWithoutExtension(path), "Importata da " + Path.GetFileName(path));
        try
        {
            for (int i = 0; i < groups.Count; i++)
            {
                int id = l.NextResourceId++;
                if (IcoFile.IsPlaceholder(groups[i])) continue;
                var ico = IcoFile.Write(groups[i]);
                var largest = groups[i].OrderByDescending(g => g.Width).First();
                var entry = new IconEntry { ResourceId = id };
                Store(l, entry, $"{l.Name} {id}.ico", ico,
                    new ConversionResult(ico, largest.Width, largest.Height, true));
                l.Icons.Add(entry);
            }
            Save(l);
            Rebuild(l);
            return l;
        }
        catch
        {
            Directory.Delete(LibraryDir(l), true);
            throw;
        }
    }

    /// <summary>Scrive originale e icona convertita e aggiorna i metadati della voce.</summary>
    public void Store(IconLibrary l, IconEntry entry, string fileName, byte[] original, ConversionResult result)
    {
        var images = IcoFile.Parse(result.Ico);
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var originalRel = Path.Combine("originals", $"{entry.ResourceId:D5}-{Guid.NewGuid():N}{ext}");
        var convertedRel = Path.Combine("icons", $"{entry.ResourceId:D5}.ico");
        Directory.CreateDirectory(FullPath(l, "originals"));
        Directory.CreateDirectory(FullPath(l, "icons"));
        File.WriteAllBytes(FullPath(l, originalRel), original);
        WriteAtomic(FullPath(l, convertedRel), result.Ico);

        entry.OriginalName = Path.GetFileName(fileName);
        if (entry.DisplayName.Length == 0) entry.DisplayName = Path.GetFileNameWithoutExtension(fileName);
        entry.Format = ext.TrimStart('.').ToUpperInvariant();
        entry.OriginalWidth = result.Width;
        entry.OriginalHeight = result.Height;
        entry.FileSize = original.LongLength;
        entry.HasTransparency = result.HasTransparency;
        entry.Resolutions = images.Select(i => i.Width).Distinct().OrderBy(x => x).ToList();
        entry.ImportedAt = DateTime.Now;
        entry.OriginalPath = originalRel;
        entry.ConvertedPath = convertedRel;
        entry.Sha256 = Hash(original);
    }

    public void RenameIcon(IconLibrary l, IconEntry entry, string name)
    {
        var valid = Required(name);
        Backup(l);
        entry.DisplayName = valid;
        Save(l);
    }

    /// <summary>Elimina le icone. Gli originali restano su disco e gli altri ID non cambiano.</summary>
    public void DeleteIcons(IconLibrary l, IReadOnlyCollection<IconEntry> entries)
    {
        if (entries.Count == 0) return;
        Backup(l);
        var ids = entries.Select(e => e.Id).ToHashSet();
        l.Icons.RemoveAll(e => ids.Contains(e.Id));
        Save(l);
        Rebuild(l);
    }

    public void Backup(IconLibrary l, string reason = BackupService.Automatic) => Backups.Create(LibraryDir(l), l.Id, reason);

    public void Rebuild(IconLibrary l)
    {
        var byId = l.Icons.ToDictionary(e => e.ResourceId);
        var groups = new List<IReadOnlyList<IcoImage>>();
        for (int id = 1; id < l.NextResourceId; id++)
            groups.Add(byId.TryGetValue(id, out var e)
                ? IcoFile.Parse(File.ReadAllBytes(FullPath(l, e.ConvertedPath)))
                : IcoFile.Placeholder());
        WriteAtomic(IclPath(l), IconLibraryBuilder.Build(groups));
    }

    public IconLibrary Restore(BackupInfo backup)
    {
        var restored = BackupService.ReadLibrary(backup.Path);
        var target = LibraryDir(restored);
        var temp = target + ".ripristino";
        var previous = target + ".precedente";
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        if (Directory.Exists(previous)) Directory.Delete(previous, true);
        ZipFile.ExtractToDirectory(backup.Path, temp);

        var current = LoadAll().FirstOrDefault(x => x.Id == restored.Id);
        if (current is not null)
        {
            Backup(current, "prima-del-ripristino");
            // Non riutilizzare ID già assegnati e non perdere originali più recenti.
            restored.NextResourceId = Math.Max(restored.NextResourceId, current.NextResourceId);
            var originals = Path.Combine(target, "originals");
            if (Directory.Exists(originals))
            {
                Directory.CreateDirectory(Path.Combine(temp, "originals"));
                foreach (var f in Directory.GetFiles(originals))
                {
                    var dest = Path.Combine(temp, "originals", Path.GetFileName(f));
                    if (!File.Exists(dest)) File.Copy(f, dest);
                }
            }
            restored.IsPrimary = current.IsPrimary;
        }
        else restored.IsPrimary = !LoadAll().Any(x => x.IsPrimary);

        if (Directory.Exists(target)) Directory.Move(target, previous);
        Directory.Move(temp, target);
        if (Directory.Exists(previous)) Directory.Delete(previous, true);
        Save(restored);
        Rebuild(restored);
        return restored;
    }

    public void Save(IconLibrary l) =>
        WriteAtomic(Path.Combine(LibraryDir(l), "catalog.json"), JsonSerializer.SerializeToUtf8Bytes(l, Json));

    public static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

    private static string Required(string name) =>
        string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Il nome non può essere vuoto.") : name.Trim();

    private static void WriteAtomic(string path, byte[] data)
    {
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, data);
        File.Move(temp, path, true);
    }

    private static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        foreach (var d in Directory.GetDirectories(from)) CopyDirectory(d, Path.Combine(to, Path.GetFileName(d)));
    }
}
