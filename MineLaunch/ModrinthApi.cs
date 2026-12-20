using System.Text.Json.Nodes;

namespace MineLaunch;

/// <summary>Cliente mínimo de la API pública de Modrinth (no necesita clave).</summary>
public static class ModrinthApi
{
    const string Base = "https://api.modrinth.com/v2";

    public static async Task<JsonObject> SearchAsync(
        string query, string type, string mcVersion, string loader, int offset, CancellationToken ct)
    {
        var facets = new List<string> { $"[\"project_type:{type}\"]" };
        if (type != "modpack" && !string.IsNullOrWhiteSpace(mcVersion))
            facets.Add($"[\"versions:{mcVersion.Trim().Replace("\"", "")}\"]");
        if (type == "mod" && !string.IsNullOrWhiteSpace(loader))
            facets.Add($"[\"categories:{loader.Trim().Replace("\"", "")}\"]");

        string f = "[" + string.Join(",", facets) + "]";
        string index = string.IsNullOrWhiteSpace(query) ? "downloads" : "relevance";
        string url = $"{Base}/search?query={Uri.EscapeDataString(query ?? "")}" +
                     $"&facets={Uri.EscapeDataString(f)}&limit=30&offset={offset}&index={index}";

        var text = await MojangApi.Http.GetStringAsync(url, ct);
        return JsonNode.Parse(text).AsObject();
    }

    /// <summary>Última versión compatible (prefiere "release" sobre beta/alpha).</summary>
    public static async Task<JsonNode> LatestVersionAsync(
        string projectId, string type, string mc, string loader, CancellationToken ct)
    {
        var q = new List<string>();
        if (type == "mod" && !string.IsNullOrWhiteSpace(loader))
            q.Add("loaders=" + Uri.EscapeDataString($"[\"{loader}\"]"));
        if (type != "modpack" && !string.IsNullOrWhiteSpace(mc))
            q.Add("game_versions=" + Uri.EscapeDataString($"[\"{mc}\"]"));

        string url = $"{Base}/project/{projectId}/version" + (q.Count > 0 ? "?" + string.Join("&", q) : "");
        var arr = JsonNode.Parse(await MojangApi.Http.GetStringAsync(url, ct)).AsArray();
        if (arr.Count == 0) return null;
        foreach (var v in arr)
            if ((string)v["version_type"] == "release") return v;
        return arr[0];
    }

    public static async Task<JsonNode> GetVersionAsync(string versionId, CancellationToken ct)
    {
        return JsonNode.Parse(await MojangApi.Http.GetStringAsync($"{Base}/version/{versionId}", ct));
    }

    /// <summary>Descarga el archivo principal de una versión. Devuelve la ruta del archivo.</summary>
    public static async Task<string> DownloadVersionFileAsync(
        JsonNode ver, string destDir, Action<string> log, CancellationToken ct)
    {
        var files = ver["files"].AsArray();
        JsonNode f = null;
        foreach (var x in files)
            if ((bool?)x["primary"] == true) { f = x; break; }
        f ??= files[0];

        string name = Path.GetFileName((string)f["filename"]);
        string dest = Path.Combine(destDir, name);
        if (!File.Exists(dest))
        {
            log("Descargando " + name + "...");
            await MojangApi.DownloadAsync((string)f["url"], dest, (string)f["hashes"]?["sha1"], ct);
        }
        return dest;
    }

    /// <summary>Instala un proyecto y sus dependencias obligatorias. Devuelve cuántos archivos instaló.</summary>
    public static async Task<int> InstallProjectAsync(
        string projectId, string type, string mc, string loader, string destDir,
        HashSet<string> visited, Action<string> log, CancellationToken ct, string fallbackVersionId = null)
    {
        if (!visited.Add(projectId)) return 0;
        bool isDep = fallbackVersionId != null || visited.Count > 1;

        var ver = await LatestVersionAsync(projectId, type, mc, loader, ct);
        if (ver == null && fallbackVersionId != null) ver = await GetVersionAsync(fallbackVersionId, ct);
        if (ver == null)
        {
            string msg = $"No hay una versión compatible con Minecraft {mc}" +
                         (type == "mod" ? $" y {loader}" : "") + " para este proyecto.";
            if (isDep) { log("AVISO (dependencia): " + msg); return 0; }
            throw new Exception(msg);
        }

        Directory.CreateDirectory(destDir);
        await DownloadVersionFileAsync(ver, destDir, log, ct);
        int n = 1;

        if (ver["dependencies"] is JsonArray deps)
        {
            foreach (var d in deps)
            {
                if ((string)d["dependency_type"] != "required") continue;
                string pid = (string)d["project_id"];
                string vid = (string)d["version_id"];
                if (pid == null && vid != null)
                {
                    var dv = await GetVersionAsync(vid, ct);
                    pid = (string)dv["project_id"];
                }
                if (pid == null) continue;
                n += await InstallProjectAsync(pid, type, mc, loader,
                    destDir, visited, log, ct, vid);
            }
        }
        return n;
    }
}
