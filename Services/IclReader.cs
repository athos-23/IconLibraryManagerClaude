using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace IconLibraryManager.Services;

/// <summary>Estrae i gruppi di icone da librerie .icl/.dll in formato PE (non il vecchio formato a 16 bit).</summary>
public static class IclReader
{
    private sealed record Node(int Id, bool Named, int Offset, bool IsDirectory);

    public static List<List<IcoImage>> Read(byte[] file)
    {
        try { return ReadCore(file); }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("Libreria danneggiata.", ex);
        }
    }

    private static List<List<IcoImage>> ReadCore(byte[] f)
    {
        if (f.Length < 0x100 || f[0] != 'M' || f[1] != 'Z') throw new InvalidDataException("Non è una libreria di icone.");
        int pe = BitConverter.ToInt32(f, 0x3C);
        if (BitConverter.ToUInt32(f, pe) != 0x4550)
            throw new InvalidDataException("Formato non supportato (probabile libreria a 16 bit).");
        int sections = BitConverter.ToUInt16(f, pe + 6);
        int optionalSize = BitConverter.ToUInt16(f, pe + 20);
        int optional = pe + 24;
        bool is64 = BitConverter.ToUInt16(f, optional) == 0x20B;
        int rsrcRva = BitConverter.ToInt32(f, optional + (is64 ? 112 : 96) + 16);
        if (rsrcRva == 0) throw new InvalidDataException("La libreria non contiene risorse.");

        var map = new List<(int Va, int Size, int Raw)>();
        for (int i = 0; i < sections; i++)
        {
            int h = optional + optionalSize + i * 40;
            map.Add((BitConverter.ToInt32(f, h + 12),
                     Math.Max(BitConverter.ToInt32(f, h + 8), BitConverter.ToInt32(f, h + 16)),
                     BitConverter.ToInt32(f, h + 20)));
        }
        int ToOffset(int rva)
        {
            foreach (var s in map)
                if (rva >= s.Va && rva < s.Va + s.Size) return rva - s.Va + s.Raw;
            throw new InvalidDataException("Indirizzo di risorsa non valido.");
        }
        int root = ToOffset(rsrcRva);

        List<Node> Entries(int dir)
        {
            int count = BitConverter.ToUInt16(f, root + dir + 12) + BitConverter.ToUInt16(f, root + dir + 14);
            var list = new List<Node>();
            for (int i = 0; i < count; i++)
            {
                int e = root + dir + 16 + i * 8;
                uint name = BitConverter.ToUInt32(f, e);
                uint target = BitConverter.ToUInt32(f, e + 4);
                list.Add(new Node((int)(name & 0x7FFFFFFF), (name & 0x80000000) != 0,
                    (int)(target & 0x7FFFFFFF), (target & 0x80000000) != 0));
            }
            return list;
        }
        byte[] Data(Node node)
        {
            var leaf = node.IsDirectory ? Entries(node.Offset).First() : node;
            int rva = BitConverter.ToInt32(f, root + leaf.Offset);
            int size = BitConverter.ToInt32(f, root + leaf.Offset + 4);
            return f.AsSpan(ToOffset(rva), size).ToArray();
        }

        var types = Entries(0);
        var iconType = types.FirstOrDefault(t => !t.Named && t.Id == 3);
        var groupType = types.FirstOrDefault(t => !t.Named && t.Id == 14);
        if (iconType is null || groupType is null) throw new InvalidDataException("La libreria non contiene icone.");
        var iconNodes = Entries(iconType.Offset).Where(n => !n.Named).ToDictionary(n => n.Id);

        var result = new List<List<IcoImage>>();
        foreach (var group in Entries(groupType.Offset))
        {
            var g = Data(group);
            int count = BitConverter.ToUInt16(g, 4);
            var images = new List<IcoImage>();
            for (int i = 0; i < count; i++)
            {
                int e = 6 + i * 14;
                int id = BitConverter.ToUInt16(g, e + 12);
                if (!iconNodes.TryGetValue(id, out var node)) continue;
                int w = g[e] == 0 ? 256 : g[e];
                int h = g[e + 1] == 0 ? 256 : g[e + 1];
                images.Add(new IcoImage(w, h, BitConverter.ToUInt16(g, e + 6), Data(node)));
            }
            if (images.Count == 0) throw new InvalidDataException("Gruppo di icone vuoto.");
            // Al massimo 16 immagini per gruppo: si tengono le migliori.
            result.Add(images.OrderByDescending(i => i.BitCount).ThenByDescending(i => i.Width).Take(16)
                             .OrderBy(i => i.Width).ThenBy(i => i.BitCount).ToList());
        }
        return result;
    }
}
