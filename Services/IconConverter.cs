using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IconLibraryManager.Models;
using SkiaSharp;
using Svg.Skia;

namespace IconLibraryManager.Services;

/// <summary>Converte ICO, PNG e SVG in ICO multi-risoluzione preservando trasparenza e proporzioni.</summary>
public sealed class IconConverter : IIconConverter
{
    private static readonly int[] Sizes = { 16, 24, 32, 48, 64, 128, 256 };
    private const int MaxSide = 8192;

    public ConversionResult Convert(byte[] data, string extension) => extension switch
    {
        ".png" => FromRaster(data),
        ".svg" => FromSvg(data),
        ".ico" => FromIco(data),
        _ => throw new InvalidDataException("Formato non accettato.")
    };

    private static ConversionResult FromRaster(byte[] data)
    {
        using var source = Decode(data);
        var images = SizesFor(Math.Max(source.Width, source.Height)).Select(s => Encode(Scale(source, s))).ToList();
        return new ConversionResult(IcoFile.Write(images), source.Width, source.Height, HasAlpha(source));
    }

    private static ConversionResult FromIco(byte[] data)
    {
        var existing = IcoFile.Parse(data);
        var best = existing.OrderByDescending(i => i.Width).ThenByDescending(i => i.BitCount).First();
        using var source = Decode(IcoFile.Write(new[] { best }));
        // Le risoluzioni già presenti vengono conservate; si generano solo quelle mancanti.
        var bySize = existing.GroupBy(i => i.Width)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.BitCount).First());
        foreach (var s in SizesFor(best.Width))
            if (!bySize.ContainsKey(s)) bySize[s] = Encode(Scale(source, s));
        var images = bySize.Values.OrderByDescending(i => Sizes.Contains(i.Width)).ThenByDescending(i => i.Width)
            .Take(16).OrderBy(i => i.Width).ToList();
        return new ConversionResult(IcoFile.Write(images), best.Width, best.Height, HasAlpha(source));
    }

    private static ConversionResult FromSvg(byte[] data)
    {
        using var svg = new SKSvg();
        using var stream = new MemoryStream(data);
        var picture = svg.Load(stream) ?? throw new InvalidDataException("SVG non valido.");
        var bounds = picture.CullRect;
        if (!(bounds.Width > 0) || !(bounds.Height > 0)) throw new InvalidDataException("SVG senza dimensioni.");

        var images = new List<IcoImage>();
        bool transparent = false;
        foreach (var size in Sizes)
        {
            var bitmap = Draw(size, canvas =>
            {
                float scale = Math.Min(size / bounds.Width, size / bounds.Height);
                canvas.Translate((size - bounds.Width * scale) / 2, (size - bounds.Height * scale) / 2);
                canvas.Scale(scale);
                canvas.Translate(-bounds.Left, -bounds.Top);
                canvas.DrawPicture(picture);
            });
            if (size == 256) transparent = HasAlpha(bitmap);
            images.Add(Encode(bitmap));
        }
        return new ConversionResult(IcoFile.Write(images), (int)Math.Ceiling(bounds.Width),
            (int)Math.Ceiling(bounds.Height), transparent);
    }

    /// <summary>Non si ingrandiscono le immagini raster, salvo quelle più piccole di 16 pixel.</summary>
    private static IEnumerable<int> SizesFor(int side)
    {
        var list = Sizes.Where(s => s <= side).ToList();
        return list.Count > 0 ? list : new List<int> { 16 };
    }

    private static SKBitmap Decode(byte[] data)
    {
        using (var stream = new MemoryStream(data))
        using (var codec = SKCodec.Create(stream))
        {
            if (codec is null) throw new InvalidDataException("Immagine non valida.");
            if (codec.Info.Width > MaxSide || codec.Info.Height > MaxSide)
                throw new InvalidDataException($"Immagine troppo grande (massimo {MaxSide} pixel).");
        }
        return SKBitmap.Decode(data) ?? throw new InvalidDataException("Immagine non decodificabile.");
    }

    private static SKBitmap Scale(SKBitmap source, int size)
    {
        // Riduzione a passi di metà per evitare scalettature sulle misure piccole.
        var current = source;
        while (Math.Max(current.Width, current.Height) >= size * 2)
        {
            var half = current.Resize(new SKImageInfo(Math.Max(1, current.Width / 2), Math.Max(1, current.Height / 2),
                SKColorType.Bgra8888, SKAlphaType.Premul), SKFilterQuality.Medium)
                ?? throw new InvalidOperationException("Ridimensionamento non riuscito.");
            if (current != source) current.Dispose();
            current = half;
        }
        float scale = Math.Min((float)size / current.Width, (float)size / current.Height);
        float w = current.Width * scale, h = current.Height * scale;
        var result = Draw(size, canvas =>
        {
            using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
            canvas.DrawBitmap(current, SKRect.Create((size - w) / 2, (size - h) / 2, w, h), paint);
        });
        if (current != source) current.Dispose();
        return result;
    }

    private static SKBitmap Draw(int size, Action<SKCanvas> paint)
    {
        using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        paint(surface.Canvas);
        surface.Canvas.Flush();
        var bitmap = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        if (!surface.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0))
            throw new InvalidOperationException("Lettura dei pixel non riuscita.");
        return bitmap;
    }

    private static IcoImage Encode(SKBitmap bitmap)
    {
        using (bitmap)
        {
            if (bitmap.Width < 256) return IcoFile.FromBgra(bitmap.Width, bitmap.Height, bitmap.Bytes);
            using var image = SKImage.FromBitmap(bitmap);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            return new IcoImage(bitmap.Width, bitmap.Height, 32, png.ToArray());
        }
    }

    private static bool HasAlpha(SKBitmap bitmap)
    {
        for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
                if (bitmap.GetPixel(x, y).Alpha < 255) return true;
        return false;
    }
}
