using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace IconLibraryManager.Services;

public sealed record IcoImage(int Width, int Height, int BitCount, byte[] Data);

/// <summary>Lettura e scrittura del formato ICO.</summary>
public static class IcoFile
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public static List<IcoImage> Parse(byte[] file)
    {
        if (file.Length < 22 || U16(file, 0) != 0 || U16(file, 2) != 1)
            throw new InvalidDataException("Il file non è un'icona ICO valida.");
        int count = U16(file, 4);
        if (count == 0 || 6 + count * 16 > file.Length)
            throw new InvalidDataException("Indice ICO danneggiato.");

        var images = new List<IcoImage>();
        for (int i = 0; i < count; i++)
        {
            int e = 6 + i * 16;
            long size = BitConverter.ToUInt32(file, e + 8);
            long offset = BitConverter.ToUInt32(file, e + 12);
            if (size < 16 || offset < 6 || offset + size > file.Length)
                throw new InvalidDataException("Immagine ICO fuori dai limiti del file.");
            var data = file.AsSpan((int)offset, (int)size).ToArray();
            images.Add(Describe(data, file[e], file[e + 1], U16(file, e + 6)));
        }
        return images;
    }

    private static IcoImage Describe(byte[] data, int w, int h, int bits)
    {
        if (IsPng(data))
        {
            if (data.Length < 24) throw new InvalidDataException("PNG interno troncato.");
            return new IcoImage(BigEndian(data, 16), BigEndian(data, 20), 32, data);
        }
        if (data.Length < 40) throw new InvalidDataException("Bitmap interna troncata.");
        int width = BitConverter.ToInt32(data, 4);
        int height = BitConverter.ToInt32(data, 8) / 2;
        int bitCount = U16(data, 14);
        if (width <= 0) width = w == 0 ? 256 : w;
        if (height <= 0) height = h == 0 ? 256 : h;
        return new IcoImage(width, height, bitCount == 0 ? bits : bitCount, data);
    }

    public static bool IsPng(byte[] data) => data.Length >= 8 && data.AsSpan(0, 8).SequenceEqual(PngSignature);

    public static byte[] Write(IReadOnlyList<IcoImage> images)
    {
        if (images.Count == 0) throw new ArgumentException("Nessuna immagine da scrivere.");
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)images.Count);
        int offset = 6 + images.Count * 16;
        foreach (var img in images)
        {
            w.Write((byte)(img.Width >= 256 ? 0 : img.Width));
            w.Write((byte)(img.Height >= 256 ? 0 : img.Height));
            w.Write((byte)0); w.Write((byte)0);
            w.Write((ushort)1); w.Write((ushort)img.BitCount);
            w.Write(img.Data.Length);
            w.Write(offset);
            offset += img.Data.Length;
        }
        foreach (var img in images) w.Write(img.Data);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Crea un'immagine DIB a 32 bit da pixel BGRA non premoltiplicati, righe dall'alto.</summary>
    public static IcoImage FromBgra(int width, int height, byte[] bgra)
    {
        if (bgra.Length != width * height * 4) throw new ArgumentException("Dimensione dei pixel non coerente.");
        int stride = width * 4;
        int maskStride = (width + 31) / 32 * 4;
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(40); w.Write(width); w.Write(height * 2);
        w.Write((ushort)1); w.Write((ushort)32);
        w.Write(0); w.Write(stride * height + maskStride * height);
        w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = height - 1; y >= 0; y--) w.Write(bgra, y * stride, stride);
        for (int y = height - 1; y >= 0; y--)
        {
            var row = new byte[maskStride];
            for (int x = 0; x < width; x++)
                if (bgra[y * stride + x * 4 + 3] == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
            w.Write(row);
        }
        w.Flush();
        return new IcoImage(width, height, 32, ms.ToArray());
    }

    /// <summary>Icona trasparente che occupa la posizione di un'icona eliminata.</summary>
    public static List<IcoImage> Placeholder() =>
        new[] { 16, 32 }.Select(s => FromBgra(s, s, new byte[s * s * 4])).ToList();

    public static bool IsPlaceholder(IReadOnlyList<IcoImage> images)
    {
        var p = Placeholder();
        return images.Count == p.Count && images.Zip(p).All(z => z.First.Data.AsSpan().SequenceEqual(z.Second.Data));
    }

    private static int U16(byte[] b, int o) => BitConverter.ToUInt16(b, o);
    private static int BigEndian(byte[] b, int o) => (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];
}
