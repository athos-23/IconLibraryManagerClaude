using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using IconLibraryManager.Models;

namespace IconLibraryManager.Services;

/// <summary>Backup ZIP completi di una libreria: catalogo, originali, icone convertite e file .icl.</summary>
public sealed class BackupService
{
    public const string Automatic = "automatico";
    private const int KeepAutomatic = 30;
    private const string Stamp = "yyyyMMdd-HHmmss-fff";
    private readonly string _root;

    public BackupService(string dataRoot) => _root = Path.Combine(dataRoot, "Backups");

    public string Create(string libraryDir, Guid libraryId, string reason)
    {
        var dir = Path.Combine(_root, libraryId.ToString("N"));
        Directory.CreateDirectory(dir);
        var time = DateTime.Now;
        string path;
        while (File.Exists(path = Path.Combine(dir, $"{time.ToString(Stamp, CultureInfo.InvariantCulture)}_{reason}.zip")))
            time = time.AddMilliseconds(1);
        var temp = path + ".tmp";
        File.Delete(temp);
        ZipFile.CreateFromDirectory(libraryDir, temp);
        File.Move(temp, path);

        // Si sfoltiscono solo i backup automatici; gli altri restano.
        foreach (var old in Directory.GetFiles(dir, $"*_{Automatic}.zip").OrderByDescending(f => f).Skip(KeepAutomatic))
            File.Delete(old);
        return path;
    }

    public List<BackupInfo> List()
    {
        var result = new List<BackupInfo>();
        if (!Directory.Exists(_root)) return result;
        foreach (var file in Directory.GetFiles(_root, "*.zip", SearchOption.AllDirectories))
        {
            try
            {
                var library = ReadLibrary(file);
                var parts = Path.GetFileNameWithoutExtension(file).Split('_', 2);
                var time = DateTime.ParseExact(parts[0], Stamp, CultureInfo.InvariantCulture);
                result.Add(new BackupInfo(file, library.Id, library.Name, time, parts[1], new FileInfo(file).Length));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or FormatException or IndexOutOfRangeException)
            {
                // Un backup illeggibile non deve nascondere gli altri.
            }
        }
        return result.OrderByDescending(b => b.CreatedAt).ToList();
    }

    public static IconLibrary ReadLibrary(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var entry = zip.GetEntry("catalog.json") ?? throw new InvalidDataException("Backup senza catalogo.");
        using var stream = entry.Open();
        return JsonSerializer.Deserialize<IconLibrary>(stream) ?? throw new InvalidDataException("Catalogo vuoto.");
    }
}
