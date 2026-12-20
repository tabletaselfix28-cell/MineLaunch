using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace MineLaunch;

public static class MojangApi
{
    const string ManifestUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";

    public static readonly HttpClient Http = CreateClient();
    static JsonObject _manifest;

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("MineLaunch/1.1");
        return c;
    }

    public static async Task<JsonObject> GetManifestAsync(CancellationToken ct = default)
    {
        if (_manifest == null)
        {
            var text = await Http.GetStringAsync(ManifestUrl, ct);
            _manifest = JsonNode.Parse(text).AsObject();
        }
        return _manifest;
    }

    public static async Task<List<(string Id, string Type)>> ListVersionsAsync(CancellationToken ct = default)
    {
        var m = await GetManifestAsync(ct);
        var list = new List<(string, string)>();
        foreach (var v in m["versions"].AsArray())
            list.Add(((string)v["id"], (string)v["type"]));
        return list;
    }

    public static async Task DownloadVersionJsonAsync(string root, string id, CancellationToken ct)
    {
        var m = await GetManifestAsync(ct);
        JsonNode found = null;
        foreach (var v in m["versions"].AsArray())
            if ((string)v["id"] == id) { found = v; break; }
        if (found == null)
            throw new Exception($"La versión '{id}' no existe en el manifest de Mojang.");

        var dest = Path.Combine(root, "versions", id, id + ".json");
        await DownloadAsync((string)found["url"], dest, (string)found["sha1"], ct);
    }

    /// <summary>Descarga a un .part, verifica SHA1 (si se da) y mueve al destino. 3 intentos.</summary>
    public static async Task DownloadAsync(string url, string dest, string sha1, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        var tmp = dest + ".part";
        Exception last = null;

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using (var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    resp.EnsureSuccessStatusCode();
                    using var fs = File.Create(tmp);
                    await resp.Content.CopyToAsync(fs, ct);
                }

                if (!string.IsNullOrEmpty(sha1) && !Sha1Matches(tmp, sha1))
                    throw new Exception("SHA1 incorrecto en " + url);

                File.Move(tmp, dest, true);
                return;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                last = ex;
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                await Task.Delay(500 * attempt, ct);
            }
        }
        throw new Exception($"No se pudo descargar {url}: {last?.Message}");
    }

    public static bool Sha1Matches(string path, string sha1)
    {
        using var fs = File.OpenRead(path);
        var hash = Convert.ToHexString(SHA1.HashData(fs));
        return hash.Equals(sha1, StringComparison.OrdinalIgnoreCase);
    }
}
