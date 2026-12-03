using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace IconLibraryManager.Services;

/// <summary>
/// Genera una libreria .icl: un file PE32+ di sole risorse (RT_ICON e RT_GROUP_ICON).
/// Il gruppo N occupa la posizione N-1; i numeri liberi vanno riempiti con segnaposto.
/// </summary>
public static class IconLibraryBuilder
{
    public const int MaxIcons = 4095;
    private const int ImagesPerGroup = 16;
    private const int SectionRva = 0x1000;
    private const int FileAlign = 0x200;
    private const int RtIcon = 3;
    private const int RtGroupIcon = 14;

    public static byte[] Build(IReadOnlyList<IReadOnlyList<IcoImage>> groups)
    {
        if (groups.Count > MaxIcons) throw new InvalidOperationException($"Limite di {MaxIcons} icone per libreria.");

        var icons = new List<(int Id, byte[] Data)>();
        var groupData = new List<(int Id, byte[] Data)>();
        for (int g = 0; g < groups.Count; g++)
        {
            var images = groups[g];
            if (images.Count is 0 or > ImagesPerGroup)
                throw new InvalidDataException($"L'icona {g + 1} ha un numero di immagini non valido.");
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)images.Count);
            for (int k = 0; k < images.Count; k++)
            {
                var img = images[k];
                int id = g * ImagesPerGroup + k + 1;
                w.Write((byte)(img.Width >= 256 ? 0 : img.Width));
                w.Write((byte)(img.Height >= 256 ? 0 : img.Height));
                w.Write((byte)(img.BitCount < 8 ? 1 << img.BitCount : 0)); w.Write((byte)0);
                w.Write((ushort)1); w.Write((ushort)img.BitCount);
                w.Write(img.Data.Length);
                w.Write((ushort)id);
                icons.Add((id, img.Data));
            }
            w.Flush();
            groupData.Add((g + 1, ms.ToArray()));
        }

        var types = new List<(int Type, List<(int Id, byte[] Data)> Items)>();
        if (icons.Count > 0) types.Add((RtIcon, icons));
        if (groupData.Count > 0) types.Add((RtGroupIcon, groupData));
        return WritePe(BuildResourceSection(types));
    }

    private static byte[] BuildResourceSection(List<(int Type, List<(int Id, byte[] Data)> Items)> types)
    {
        int total = types.Sum(t => t.Items.Count);
        int typeDirs = 16 + types.Count * 8;
        int langDirs = typeDirs + types.Sum(t => 16 + t.Items.Count * 8);
        int dataEntries = langDirs + total * 24;
        int dataStart = Align(dataEntries + total * 16, 8);
        int length = dataStart + types.Sum(t => t.Items.Sum(i => Align(i.Data.Length, 8)));
        var s = new byte[length];

        WriteDirectory(s, 0, types.Count);
        int typeOffset = typeDirs, langOffset = langDirs, entryOffset = dataEntries, dataOffset = dataStart;
        for (int t = 0; t < types.Count; t++)
        {
            var (type, items) = types[t];
            Put32(s, 16 + t * 8, type);
            Put32(s, 16 + t * 8 + 4, unchecked((int)0x80000000) | typeOffset);
            WriteDirectory(s, typeOffset, items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                Put32(s, typeOffset + 16 + i * 8, items[i].Id);
                Put32(s, typeOffset + 16 + i * 8 + 4, unchecked((int)0x80000000) | langOffset);
                WriteDirectory(s, langOffset, 1);
                Put32(s, langOffset + 16, 0); // lingua neutra
                Put32(s, langOffset + 20, entryOffset);
                Put32(s, entryOffset, SectionRva + dataOffset);
                Put32(s, entryOffset + 4, items[i].Data.Length);
                items[i].Data.CopyTo(s, dataOffset);
                dataOffset += Align(items[i].Data.Length, 8);
                entryOffset += 16;
                langOffset += 24;
            }
            typeOffset += 16 + items.Count * 8;
        }
        return s;
    }

    private static void WriteDirectory(byte[] s, int offset, int idEntries) =>
        BitConverter.GetBytes((ushort)idEntries).CopyTo(s, offset + 14);

    private static byte[] WritePe(byte[] rsrc)
    {
        int rawSize = Align(rsrc.Length, FileAlign);
        var file = new byte[FileAlign + rawSize];
        var w = new BinaryWriter(new MemoryStream(file));
        w.Write((ushort)0x5A4D);
        w.Seek(0x3C, SeekOrigin.Begin); w.Write(0x80);
        w.Seek(0x80, SeekOrigin.Begin); w.Write(0x00004550);
        // Intestazione COFF
        w.Write((ushort)0x8664); w.Write((ushort)1); w.Write(0); w.Write(0); w.Write(0);
        w.Write((ushort)240); w.Write((ushort)0x2022);
        // Intestazione opzionale PE32+
        w.Write((ushort)0x20B); w.Write((byte)14); w.Write((byte)0);
        w.Write(0); w.Write(rawSize); w.Write(0); w.Write(0); w.Write(SectionRva);
        w.Write(0x180000000L); w.Write(0x1000); w.Write(FileAlign);
        w.Write((ushort)6); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0);
        w.Write((ushort)6); w.Write((ushort)0); w.Write(0);
        w.Write(SectionRva + Align(Math.Max(rsrc.Length, 1), 0x1000)); w.Write(FileAlign); w.Write(0);
        w.Write((ushort)2); w.Write((ushort)0x0160);
        w.Write(0x100000L); w.Write(0x1000L); w.Write(0x100000L); w.Write(0x1000L);
        w.Write(0); w.Write(16);
        for (int i = 0; i < 16; i++)
        {
            w.Write(i == 2 && rsrc.Length > 0 ? SectionRva : 0);
            w.Write(i == 2 ? rsrc.Length : 0);
        }
        // Sezione .rsrc
        w.Write(new byte[] { (byte)'.', (byte)'r', (byte)'s', (byte)'r', (byte)'c', 0, 0, 0 });
        w.Write(rsrc.Length); w.Write(SectionRva); w.Write(rawSize); w.Write(FileAlign);
        w.Write(0); w.Write(0); w.Write(0); w.Write(0x40000040);
        w.Flush();
        rsrc.CopyTo(file, FileAlign);
        return file;
    }

    private static void Put32(byte[] s, int offset, int value) => BitConverter.GetBytes(value).CopyTo(s, offset);
    private static int Align(int value, int alignment) => (value + alignment - 1) / alignment * alignment;
}
