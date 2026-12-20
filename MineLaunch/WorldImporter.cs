using System.IO.Compression;

namespace MineLaunch;

/// <summary>Importa mapas (mundos) a la carpeta saves del perfil.</summary>
public static class WorldImporter
{
    public static string ImportZip(string zipPath, string gameDir)
    {
        string saves = Path.Combine(gameDir, "saves");
        Directory.CreateDirectory(saves);

        using var zip = ZipFile.OpenRead(zipPath);
        var lv = zip.Entries
            .Where(e => e.Name == "level.dat" && !e.FullName.StartsWith("__MACOSX/"))
            .OrderBy(e => e.FullName.Count(c => c == '/'))
            .FirstOrDefault();
        if (lv == null)
            throw new Exception("El .zip no parece un mundo de Minecraft (no contiene level.dat).");

        string prefix = lv.FullName.Substring(0, lv.FullName.Length - "level.dat".Length);
        string worldName = prefix == ""
            ? Path.GetFileNameWithoutExtension(zipPath)
            : prefix.TrimEnd('/').Split('/').Last();

        string dest = UniqueDir(saves, Clean(worldName));
        Directory.CreateDirectory(dest);

        foreach (var e in zip.Entries)
        {
            if (e.FullName.StartsWith("__MACOSX/") || !e.FullName.StartsWith(prefix)) continue;
            string rel = e.FullName.Substring(prefix.Length);
            if (rel.Length == 0) continue;

            string target = SafeCombine(dest, rel);
            if (e.FullName.EndsWith("/"))
            {
                Directory.CreateDirectory(target);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                e.ExtractToFile(target, true);
            }
        }
        return dest;
    }

    public static string ImportFolder(string folder, string gameDir)
    {
        if (!File.Exists(Path.Combine(folder, "level.dat")))
            throw new Exception("La carpeta no parece un mundo de Minecraft (no contiene level.dat).");

        string saves = Path.Combine(gameDir, "saves");
        Directory.CreateDirectory(saves);
        string dest = UniqueDir(saves, Clean(Path.GetFileName(folder.TrimEnd('\\', '/'))));
        CopyDir(folder, dest);
        return dest;
    }

    static void CopyDir(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src))
            File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(src))
            CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
    }

    static string UniqueDir(string parent, string name)
    {
        string p = Path.Combine(parent, name);
        int i = 2;
        while (Directory.Exists(p)) p = Path.Combine(parent, $"{name} ({i++})");
        return p;
    }

    static string Clean(string n)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
        return string.IsNullOrWhiteSpace(n) ? "Mundo" : n.Trim();
    }

    /// <summary>Evita rutas con ".." (zip slip).</summary>
    public static string SafeCombine(string baseDir, string rel)
    {
        string b = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(Path.Combine(baseDir, rel));
        if (!full.StartsWith(b, StringComparison.OrdinalIgnoreCase))
            throw new Exception("Ruta no permitida dentro del archivo: " + rel);
        return full;
    }
}
