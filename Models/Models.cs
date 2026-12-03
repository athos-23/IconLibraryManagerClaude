using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace IconLibraryManager.Models;

public sealed class IconEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int ResourceId { get; set; }
    public string OriginalName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Format { get; set; } = "";
    public int OriginalWidth { get; set; }
    public int OriginalHeight { get; set; }
    public long FileSize { get; set; }
    public bool HasTransparency { get; set; }
    public List<int> Resolutions { get; set; } = new();
    public DateTime ImportedAt { get; set; }
    public string OriginalPath { get; set; } = "";
    public string ConvertedPath { get; set; } = "";
    public string Sha256 { get; set; } = "";

    [JsonIgnore] public int IconIndex => ResourceId - 1;
    [JsonIgnore] public string ResolutionsText => string.Join(", ", Resolutions.Select(r => $"{r}×{r}"));
    [JsonIgnore] public string DimensionsText => $"{OriginalWidth}×{OriginalHeight}";
}

public sealed class IconLibrary
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsPrimary { get; set; }
    public int NextResourceId { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public List<IconEntry> Icons { get; set; } = new();

    [JsonIgnore] public string Label => IsPrimary ? $"★ {Name}" : Name;
}

public sealed class AppSettings
{
    public bool DarkTheme { get; set; }
}

public sealed record ConversionResult(byte[] Ico, int Width, int Height, bool HasTransparency);

public sealed record ImportReport(int Imported, List<string> Duplicates, List<string> Errors)
{
    public string ToText()
    {
        var text = $"Importate: {Imported}\nDuplicati ignorati: {Duplicates.Count}\nFile non validi: {Errors.Count}";
        if (Duplicates.Count > 0) text += "\n\nDuplicati:\n" + string.Join("\n", Duplicates.Take(10));
        if (Errors.Count > 0) text += "\n\nErrori:\n" + string.Join("\n", Errors.Take(10));
        return text;
    }
}

public sealed record BackupInfo(string Path, Guid LibraryId, string LibraryName, DateTime CreatedAt, string Reason, long Size)
{
    public string SizeText => $"{Size / 1024.0:N0} KB";
}
