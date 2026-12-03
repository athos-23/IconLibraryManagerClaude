using System;
using System.IO;
using System.Linq;
using System.Text;

namespace IconLibraryManager.Services;

/// <summary>Prova automatica usata da GitHub Actions: importa PNG, SVG e ICO e genera una libreria.</summary>
public static class SelfTest
{
    private const string Svg = "<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'><circle cx='50' cy='50' r='40' fill='#2a7de1'/></svg>";

    public static int Run(string folder)
    {
        Directory.CreateDirectory(folder);
        var log = Path.Combine(folder, "selftest.log");
        try
        {
            var input = Path.Combine(folder, "input");
            Directory.CreateDirectory(input);
            File.WriteAllText(Path.Combine(input, "cerchio.svg"), Svg, new UTF8Encoding(false));
            // PNG 1x1: verifica anche l'ingrandimento delle immagini minuscole.
            File.WriteAllBytes(Path.Combine(input, "punto.png"), Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg=="));

            var catalog = new CatalogService(Path.Combine(folder, "Data"));
            var importer = new IconImporter(catalog, new IconConverter());
            var library = catalog.Create("Autotest", "");
            var report = importer.Import(library, new[] { input });
            if (report.Imported != 2) throw new InvalidOperationException(report.ToText());
            if (library.Icons[0].Resolutions.Count != 7) throw new InvalidOperationException("Risoluzioni SVG mancanti.");

            var ico = Path.Combine(folder, "copia.ico");
            File.Copy(catalog.FullPath(library, library.Icons[0].ConvertedPath), ico, true);
            report = importer.Import(library, new[] { ico });
            if (report.Imported != 1) throw new InvalidOperationException(report.ToText());

            catalog.DeleteIcons(library, new[] { library.Icons[1] });
            catalog.Export(library, Path.Combine(folder, "autotest.icl"));
            if (IclReader.Read(File.ReadAllBytes(Path.Combine(folder, "autotest.icl"))).Count != 3)
                throw new InvalidOperationException("Numero di icone errato.");
            File.WriteAllText(log, "OK");
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(log, ex.ToString());
            return 1;
        }
    }
}
