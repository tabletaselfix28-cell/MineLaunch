using System.Text.Json.Nodes;

namespace MineLaunch;

/// <summary>Un resultado de busqueda de una fuente que no es Modrinth.</summary>
public class SourceHit
{
    public string Source;        // "curseforge", "hangar", "github"
    public string Id;            // id (CurseForge), "slug" (Hangar) o "owner/repo" (GitHub)
    public string Title;
    public string Author;
    public long Downloads;
    public string Description;
    public string WebUrl;
}

/// <summary>Lista de fuentes de descarga y sus tipos de contenido.</summary>
public static class ModSources
{
    public const string Modrinth = "Modrinth";
    public const string CurseForge = "CurseForge";
    public const string Hangar = "Hangar (plugins Paper)";
    public const string GitHub = "GitHub (releases)";

    public static readonly string[] All = { Modrinth, CurseForge, Hangar, GitHub };

    /// <summary>(Etiqueta, tipo interno, carpeta dentro del perfil; "" = especial).</summary>
    public static (string Label, string Type, string Folder)[] TypesFor(string source) => source switch
    {
        CurseForge => new[]
        {
            ("Mods", "mod", "mods"),
            ("Packs de recursos", "resourcepack", "resourcepacks"),
            ("Shaders", "shader", "shaderpacks"),
            ("Data packs", "datapack", ""),
            ("Plugins (servidor)", "plugin", "")
        },
        Hangar => new[] { ("Plugins (servidor)", "plugin", "") },
        GitHub => new[]
        {
            ("Mods", "mod", "mods"),
            ("Plugins (servidor)", "plugin", "")
        },
        _ => new[]
        {
            ("Mods", "mod", "mods"),
            ("Modpacks", "modpack", ""),
            ("Packs de recursos", "resourcepack", "resourcepacks"),
            ("Shaders", "shader", "shaderpacks"),
            ("Data packs", "datapack", ""),
            ("Plugins (servidor)", "plugin", "")
        }
    };

    public static async Task<(List<SourceHit> Hits, int Total)> SearchAsync(
        string source, string query, string type, string mc, string loader, int offset, string cfKey,
        CancellationToken ct)
    {
        return source switch
        {
            CurseForge => await CurseForgeApi.SearchAsync(cfKey, query, type, mc, loader, offset, ct),
            Hangar => await HangarApi.SearchAsync(query, offset, ct),
            GitHub => await GitHubApi.SearchAsync(query, type, offset, ct),
            _ => throw new InvalidOperationException("Fuente desconocida: " + source)
        };
    }

    public static async Task<int> InstallAsync(
        SourceHit hit, string type, string mc, string loader, string destDir, string cfKey,
        Action<string> log, CancellationToken ct)
    {
        Directory.CreateDirectory(destDir);
        return hit.Source switch
        {
            "curseforge" => await CurseForgeApi.InstallAsync(cfKey, hit, mc, loader, destDir,
                new HashSet<string>(), log, ct),
            "hangar" => await HangarApi.InstallAsync(hit, mc, destDir, log, ct),
            "github" => await GitHubApi.InstallAsync(hit, mc, destDir, log, ct),
            _ => throw new InvalidOperationException("Fuente desconocida.")
        };
    }

    internal static string SafeName(string name)
    {
        name = Path.GetFileName(name ?? "");
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }

    internal static async Task DownloadFileAsync(string url, string dest, Action<string> log, CancellationToken ct)
    {
        if (File.Exists(dest)) { log("Ya existe " + Path.GetFileName(dest)); return; }
        log("Descargando " + Path.GetFileName(dest) + "...");
        await MojangApi.DownloadAsync(url, dest, null, ct);
    }
}

/// <summary>API de CurseForge (requiere una clave gratuita de console.curseforge.com).</summary>
public static class CurseForgeApi
{
    const string Base = "https://api.curseforge.com/v1";
    const int GameId = 432;   // Minecraft

    static int ClassId(string type) => type switch
    {
        "mod" => 6,
        "resourcepack" => 12,
        "shader" => 6552,
        "datapack" => 6945,
        "plugin" => 5,
        "modpack" => 4471,
        _ => 6
    };

    static int LoaderId(string loader) => (loader ?? "").ToLowerInvariant() switch
    {
        "forge" => 1,
        "fabric" => 4,
        "quilt" => 5,
        "neoforge" => 6,
        _ => 0
    };

    static async Task<JsonNode> GetAsync(string key, string url, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new Exception("Falta la clave de CurseForge. Pulsa \"Clave CurseForge...\" (es gratis en console.curseforge.com).");
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("x-api-key", key.Trim());
        req.Headers.TryAddWithoutValidation("Accept", "application/json");
        using var resp = await MojangApi.Http.SendAsync(req, ct);
        if ((int)resp.StatusCode == 401 || (int)resp.StatusCode == 403)
            throw new Exception("CurseForge rechazó la clave (revisa que esté bien copiada).");
        resp.EnsureSuccessStatusCode();
        return JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
    }

    public static async Task<(List<SourceHit>, int)> SearchAsync(
        string key, string query, string type, string mc, string loader, int offset, CancellationToken ct)
    {
        string url = $"{Base}/mods/search?gameId={GameId}&classId={ClassId(type)}" +
                     $"&pageSize=30&index={offset}&sortOrder=desc" +
                     $"&sortField={(string.IsNullOrWhiteSpace(query) ? 6 : 2)}";
        if (!string.IsNullOrWhiteSpace(query)) url += "&searchFilter=" + Uri.EscapeDataString(query.Trim());
        if (!string.IsNullOrWhiteSpace(mc)) url += "&gameVersion=" + Uri.EscapeDataString(mc.Trim());
        if (type == "mod" && LoaderId(loader) > 0) url += "&modLoaderType=" + LoaderId(loader);

        var j = await GetAsync(key, url, ct);
        var list = new List<SourceHit>();
        foreach (var m in j["data"].AsArray())
        {
            list.Add(new SourceHit
            {
                Source = "curseforge",
                Id = ((long)m["id"]).ToString(),
                Title = (string)m["name"],
                Author = (string)m["authors"]?[0]?["name"] ?? "",
                Downloads = (long?)m["downloadCount"] ?? 0,
                Description = (string)m["summary"],
                WebUrl = (string)m["links"]?["websiteUrl"]
            });
        }
        int total = (int?)j["pagination"]?["totalCount"] ?? list.Count;
        return (list, total);
    }

    public static async Task<int> InstallAsync(
        string key, SourceHit hit, string mc, string loader, string destDir,
        HashSet<string> visited, Action<string> log, CancellationToken ct, bool isDep = false)
    {
        if (!visited.Add(hit.Id)) return 0;

        string url = $"{Base}/mods/{hit.Id}/files?pageSize=30";
        if (!string.IsNullOrWhiteSpace(mc)) url += "&gameVersion=" + Uri.EscapeDataString(mc.Trim());
        if (LoaderId(loader) > 0 && !isDepNoLoader(hit)) url += "&modLoaderType=" + LoaderId(loader);

        var files = (await GetAsync(key, url, ct))["data"].AsArray().ToList();
        // el mas reciente primero; prefiere "release" (releaseType 1)
        files = files.OrderByDescending(f => (string)f["fileDate"] ?? "").ToList();
        var file = files.FirstOrDefault(f => (int?)f["releaseType"] == 1) ?? files.FirstOrDefault();
        if (file == null)
        {
            string msg = $"\"{hit.Title}\" no tiene archivos para Minecraft {mc}" +
                         (LoaderId(loader) > 0 ? $" y {loader}" : "") + ".";
            if (isDep) { log("AVISO (dependencia): " + msg); return 0; }
            throw new Exception(msg);
        }

        string name = ModSources.SafeName((string)file["fileName"]);
        string dl = (string)file["downloadUrl"];
        if (string.IsNullOrEmpty(dl))
        {
            // El autor desactivó las descargas de terceros: intenta el CDN publico, si no, avisa.
            long id = (long)file["id"];
            dl = $"https://edge.forgecdn.net/files/{id / 1000}/{id % 1000}/{Uri.EscapeDataString(name)}";
            try { await ModSources.DownloadFileAsync(dl, Path.Combine(destDir, name), log, ct); }
            catch
            {
                string msg = $"El autor de \"{hit.Title}\" no permite descargarlo desde otros programas." +
                             (hit.WebUrl != null ? $" Descárgalo a mano desde: {hit.WebUrl}" : "");
                if (isDep) { log("AVISO (dependencia): " + msg); return 0; }
                throw new Exception(msg);
            }
        }
        else
        {
            await ModSources.DownloadFileAsync(dl, Path.Combine(destDir, name), log, ct);
        }
        int n = 1;

        if (file["dependencies"] is JsonArray deps)
        {
            foreach (var d in deps)
            {
                if ((int?)d["relationType"] != 3) continue;   // 3 = dependencia obligatoria
                string modId = ((long)d["modId"]).ToString();
                if (visited.Contains(modId)) continue;
                try
                {
                    var info = await GetAsync(key, $"{Base}/mods/{modId}", ct);
                    var dep = new SourceHit
                    {
                        Source = "curseforge",
                        Id = modId,
                        Title = (string)info["data"]?["name"] ?? modId,
                        WebUrl = (string)info["data"]?["links"]?["websiteUrl"]
                    };
                    n += await InstallAsync(key, dep, mc, loader, destDir, visited, log, ct, true);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { log("AVISO (dependencia " + modId + "): " + ex.Message); }
            }
        }
        return n;
    }

    // Reservado por si una dependencia no usa cargador; por ahora siempre filtra por el cargador elegido.
    static bool isDepNoLoader(SourceHit h) => false;
}

/// <summary>API publica de Hangar (plugins de Paper/Velocity/Waterfall). No necesita clave.</summary>
public static class HangarApi
{
    const string Base = "https://hangar.papermc.io/api/v1";

    public static async Task<(List<SourceHit>, int)> SearchAsync(string query, int offset, CancellationToken ct)
    {
        string url = $"{Base}/projects?limit=30&offset={offset}&sort=-downloads";
        if (!string.IsNullOrWhiteSpace(query)) url += "&q=" + Uri.EscapeDataString(query.Trim());
        var j = JsonNode.Parse(await MojangApi.Http.GetStringAsync(url, ct));

        var list = new List<SourceHit>();
        foreach (var p in j["result"].AsArray())
        {
            string owner = (string)p["namespace"]?["owner"] ?? "";
            string slug = (string)p["namespace"]?["slug"] ?? (string)p["name"];
            list.Add(new SourceHit
            {
                Source = "hangar",
                Id = slug,
                Title = (string)p["name"] ?? slug,
                Author = owner,
                Downloads = (long?)p["stats"]?["downloads"] ?? 0,
                Description = (string)p["description"],
                WebUrl = $"https://hangar.papermc.io/{owner}/{slug}"
            });
        }
        int total = (int?)j["pagination"]?["count"] ?? list.Count;
        return (list, total);
    }

    public static async Task<int> InstallAsync(
        SourceHit hit, string mc, string destDir, Action<string> log, CancellationToken ct)
    {
        string url = $"{Base}/projects/{Uri.EscapeDataString(hit.Id)}/versions?limit=1&platform=PAPER";
        if (!string.IsNullOrWhiteSpace(mc)) url += "&platformVersion=" + Uri.EscapeDataString(mc.Trim());
        var j = JsonNode.Parse(await MojangApi.Http.GetStringAsync(url, ct));
        var ver = j["result"].AsArray().FirstOrDefault();
        if (ver == null)
            throw new Exception($"\"{hit.Title}\" no tiene una versión para Paper {mc}.");

        var dl = ver["downloads"]?["PAPER"] ?? ver["downloads"]?.AsObject().Select(kv => kv.Value).FirstOrDefault();
        string link = (string)dl?["downloadUrl"];
        if (string.IsNullOrEmpty(link))
        {
            string ext = (string)dl?["externalUrl"];
            throw new Exception($"\"{hit.Title}\" se descarga desde fuera de Hangar: {ext ?? hit.WebUrl}");
        }
        string name = ModSources.SafeName((string)dl["fileInfo"]?["name"] ?? $"{hit.Id}-{(string)ver["name"]}.jar");
        await ModSources.DownloadFileAsync(link, Path.Combine(destDir, name), log, ct);
        return 1;
    }
}

/// <summary>Busca repositorios de mods/plugins en GitHub y descarga el .jar de su ultima release.</summary>
public static class GitHubApi
{
    const string Base = "https://api.github.com";

    static async Task<string> GetAsync(string url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        using var resp = await MojangApi.Http.SendAsync(req, ct);
        if ((int)resp.StatusCode == 403 || (int)resp.StatusCode == 429)
            throw new Exception("GitHub limitó las búsquedas (máximo ~10 por minuto sin cuenta). Espera un momento.");
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync(ct);
    }

    public static async Task<(List<SourceHit>, int)> SearchAsync(
        string query, string type, int offset, CancellationToken ct)
    {
        string topic = type == "plugin" ? "minecraft-plugin" : "minecraft-mod";
        string q = (string.IsNullOrWhiteSpace(query) ? "" : query.Trim() + " ") + "topic:" + topic;
        int page = offset / 30 + 1;
        var j = JsonNode.Parse(await GetAsync(
            $"{Base}/search/repositories?q={Uri.EscapeDataString(q)}&sort=stars&order=desc&per_page=30&page={page}", ct));

        var list = new List<SourceHit>();
        foreach (var r in j["items"].AsArray())
        {
            list.Add(new SourceHit
            {
                Source = "github",
                Id = (string)r["full_name"],
                Title = (string)r["name"],
                Author = (string)r["owner"]?["login"] ?? "",
                Downloads = (long?)r["stargazers_count"] ?? 0,   // en GitHub la columna muestra estrellas
                Description = (string)r["description"],
                WebUrl = (string)r["html_url"]
            });
        }
        return (list, (int?)j["total_count"] ?? list.Count);
    }

    public static async Task<int> InstallAsync(
        SourceHit hit, string mc, string destDir, Action<string> log, CancellationToken ct)
    {
        var rel = JsonNode.Parse(await GetAsync($"{Base}/repos/{hit.Id}/releases/latest", ct));
        var jars = new List<JsonNode>();
        foreach (var a in rel["assets"].AsArray())
        {
            string n = ((string)a["name"] ?? "").ToLowerInvariant();
            if (!n.EndsWith(".jar")) continue;
            if (n.Contains("sources") || n.Contains("javadoc") || n.Contains("-dev")) continue;
            jars.Add(a);
        }
        if (jars.Count == 0)
            throw new Exception($"La última release de {hit.Id} no tiene un .jar. Míralo en {hit.WebUrl}");

        // Si hay varios (uno por version de Minecraft), prefiere el que menciona la version elegida.
        var pick = jars.FirstOrDefault(a => !string.IsNullOrWhiteSpace(mc) && ((string)a["name"]).Contains(mc.Trim()))
                   ?? jars[0];
        string name = ModSources.SafeName((string)pick["name"]);
        await ModSources.DownloadFileAsync((string)pick["browser_download_url"], Path.Combine(destDir, name), log, ct);
        if (jars.Count > 1 && pick == jars[0])
            log("AVISO: la release tiene varios .jar; se descargó el primero. Comprueba que sea para tu versión.");
        return 1;
    }
}
