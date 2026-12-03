using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using IconLibraryManager.Models;

namespace IconLibraryManager.ViewModels;

public sealed record SizePreview(int Size, BitmapSource Image)
{
    public string Label => $"{Size}×{Size}";
}

public sealed class IconViewModel
{
    private readonly string _file;

    public IconViewModel(IconEntry entry, string file)
    {
        Entry = entry;
        _file = file;
        var frames = Frames();
        Preview = frames.FirstOrDefault(f => f.PixelWidth >= 48) ?? frames.LastOrDefault();
    }

    public IconEntry Entry { get; }
    public BitmapSource? Preview { get; }
    public string Name => Entry.DisplayName;

    public List<SizePreview> Sizes() =>
        Frames().GroupBy(f => f.PixelWidth).Select(g => new SizePreview(g.Key, g.Last())).ToList();

    private List<BitmapSource> Frames()
    {
        try
        {
            using var stream = File.OpenRead(_file);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            return decoder.Frames.Cast<BitmapSource>()
                .OrderBy(f => f.PixelWidth).ThenBy(f => f.Format.BitsPerPixel)
                .Select(f => { if (f.CanFreeze) f.Freeze(); return f; }).ToList();
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or ArgumentException or FileFormatException)
        {
            return new List<BitmapSource>();
        }
    }
}
