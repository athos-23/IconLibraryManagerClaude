using IconLibraryManager.Models;
using IconLibraryManager.Services;

var root = Path.Combine(Path.GetTempPath(), "ilm-test-" + Guid.NewGuid().ToString("N"));
var output = args.Length > 0 ? args[0] : Path.Combine(root, "output");
Directory.CreateDirectory(output);
Directory.CreateDirectory(Path.Combine(root, "in"));
int checks = 0;
void Check(bool ok, string what) { checks++; if (!ok) throw new Exception("TEST FALLITO: " + what); Console.WriteLine("ok  " + what); }

string Source(string name, byte r)
{
    var images = new[] { 16, 32, 48 }.Select(s =>
    {
        var p = new byte[s * s * 4];
        for (int i = 0; i < p.Length; i += 4) { p[i] = 40; p[i + 1] = 120; p[i + 2] = r; p[i + 3] = 255; }
        p[3] = 0;
        return IcoFile.FromBgra(s, s, p);
    }).ToList();
    var path = Path.Combine(root, "in", name + ".ico");
    File.WriteAllBytes(path, IcoFile.Write(images));
    return path;
}

var catalog = new CatalogService(Path.Combine(root, "data"));
var importer = new IconImporter(catalog, new PassThrough());
var lib = catalog.Create("Prova", "test");
Check(lib.IsPrimary, "la prima libreria è principale");

var a = Source("a", 10); var b = Source("b", 120); var c = Source("c", 240);
var bad = Path.Combine(root, "in", "rotto.ico"); File.WriteAllText(bad, "non è un'icona");
var report = importer.Import(lib, new[] { a, b, c, a, bad });
Check(report.Imported == 3 && report.Duplicates.Count == 1 && report.Errors.Count == 1, "importazione, duplicati e file non validi");

var groups = IclReader.Read(File.ReadAllBytes(catalog.IclPath(lib)));
Check(groups.Count == 3 && groups[0].Count == 3, "la libreria .icl viene riletta");
Check(groups[1][0].Data.SequenceEqual(IcoFile.Parse(File.ReadAllBytes(b))[0].Data), "dati delle icone identici");

var second = lib.Icons[1];
var beforeDelete = catalog.Backups.List().Count;
catalog.DeleteIcons(lib, new[] { second });
groups = IclReader.Read(File.ReadAllBytes(catalog.IclPath(lib)));
Check(groups.Count == 3 && IcoFile.IsPlaceholder(groups[1]), "l'icona eliminata lascia un segnaposto");
Check(lib.Icons.Select(i => i.ResourceId).SequenceEqual(new[] { 1, 3 }), "gli altri ID non cambiano");
Check(File.Exists(catalog.FullPath(lib, second.OriginalPath)), "l'originale è conservato");
Check(catalog.Backups.List().Count == beforeDelete + 1, "backup prima della modifica");

var backup = catalog.Backups.List()[0];
importer.Replace(lib, lib.Icons[0], Source("d", 200));
Check(lib.Icons[0].ResourceId == 1 && lib.Icons[0].DisplayName == "a", "la sostituzione mantiene ID e nome");

var restored = catalog.Restore(backup);
Check(restored.Icons.Count == 3 && restored.NextResourceId == 4, "ripristino del backup");

catalog.DeleteIcons(restored, new[] { restored.Icons[1] });
var exported = Path.Combine(output, "prova.icl");
catalog.Export(restored, exported);
var imported = catalog.ImportLibrary(exported);
Check(imported.Icons.Select(i => i.ResourceId).SequenceEqual(new[] { 1, 3 }), "importazione .icl con posizioni conservate");

var copy = catalog.Duplicate(restored);
Check(!copy.IsPrimary && File.Exists(catalog.IclPath(copy)), "duplicazione");
catalog.Delete(copy);
Check(catalog.LoadAll().All(x => x.Id != copy.Id) && catalog.Backups.List().Any(x => x.LibraryId == copy.Id), "eliminazione con backup");
Check(catalog.Restore(catalog.Backups.List().First(x => x.LibraryId == copy.Id)).Icons.Count == 2, "recupero di una libreria eliminata");

var many = Enumerable.Range(0, 600).Select(_ => (IReadOnlyList<IcoImage>)IcoFile.Placeholder()).ToList();
Check(IclReader.Read(IconLibraryBuilder.Build(many)).Count == 600, "600 icone");

Directory.Delete(Path.Combine(root, "data"), true);
Console.WriteLine($"\nTutti i {checks} controlli superati.");

sealed class PassThrough : IIconConverter
{
    public ConversionResult Convert(byte[] data, string extension)
    {
        var max = IcoFile.Parse(data).Max(i => i.Width);
        return new ConversionResult(data, max, max, true);
    }
}
