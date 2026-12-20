using System.IO.Compression;
using System.Text.Json.Nodes;

namespace MineLaunch;

/// <summary>Instala un modpack de Modrinth (.mrpack) como un perfil nuevo con su propia carpeta.</summary>
public static class ModpackInstaller
{
    public static async Task<Profile> InstallAsync(
        string mrpackPath, Settings s, Action<string> log, Action<int, string> progress, CancellationToken ct)
    {
        using var zip = ZipFile.OpenRead(mrpackPath);
        var idxEntry = zip.GetEntry("modrinth.index.json")
                       ?? throw new Exception("El archivo no es un modpack válido (falta modrinth.index.json).");

        JsonObject idx;
        using (var sr = new StreamReader(idxEntry.Open()))
            idx = JsonNode.Parse(sr.ReadToEnd()).AsObject();

        string name = (string)idx["name"] ?? "Modpack";
        var deps = idx["dependencies"]?.AsObject() ?? new JsonObject();
        string mc = (string)deps["minecraft"] ?? throw new Exception("El modpack no indica versión de Minecraft.");

        string loader = null, loaderVer = null;
        if (deps["fabric-loader"] != null) { loader = "fabric"; loaderVer = (string)deps["fabric-loader"]; }
        else if (deps["quilt-loader"] != null) { loader = "quilt"; loaderVer = (string)deps["quilt-loader"]; }
        else if (deps["forge"] != null) { loader = "forge"; loaderVer = (string)deps["forge"]; }
        else if (deps["neoforge"] != null) { loader = "neoforge"; loaderVer = (string)deps["neoforge"]; }

        string safeName = name;
        foreach (var c in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(c, '_');
        string gameDir = Path.Combine(s.RootDir, "instances", safeName);
        int i = 2;
        while (Directory.Exists(gameDir)) gameDir = Path.Combine(s.RootDir, "instances", $"{safeName} ({i++})");
        Directory.CreateDirectory(gameDir);

        string versionId = mc;
        if (loader != null)
        {
            log("Instalando " + loader + "...");
            if (loader == "fabric" || loader == "quilt")
                versionId = await LoaderInstaller.InstallAsync(s.RootDir, loader, mc, loaderVer, ct);
            else
                versionId = await LoaderInstaller.InstallForgeAsync(s.RootDir, loader, mc,
                    loader == "forge" ? mc + "-" + loaderVer : loaderVer, log, ct);
        }

        // Archivos del modpack
        var items = new List<DlItem>();
        if (idx["files"] is JsonArray files)
        {
            foreach (var f in files)
            {
                if ((string)f["env"]?["client"] == "unsupported") continue;
                string path = (string)f["path"];
                string url = (string)f["downloads"]?[0];
                if (path == null || url == null) continue;
                string dest = WorldImporter.SafeCombine(gameDir, path);
                items.Add(new DlItem(url, dest, (string)f["hashes"]?["sha1"]));
            }
        }
        log($"Descargando {items.Count} archivos del modpack...");
        await GameLauncher.ParallelDownloadAsync(items, "Modpack", progress, ct);

        // overrides (config, scripts, etc.)
        foreach (var e in zip.Entries)
        {
            string rel = null;
            if (e.FullName.StartsWith("overrides/")) rel = e.FullName.Substring("overrides/".Length);
            else if (e.FullName.StartsWith("client-overrides/")) rel = e.FullName.Substring("client-overrides/".Length);
            if (string.IsNullOrEmpty(rel)) continue;

            string target = WorldImporter.SafeCombine(gameDir, rel);
            if (e.FullName.EndsWith("/")) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            e.ExtractToFile(target, true);
        }

        return new Profile
        {
            Name = name,
            VersionId = versionId,
            GameDir = gameDir,
            RamMb = 4096
        };
    }
}
