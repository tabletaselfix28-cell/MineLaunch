using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using System.Text.RegularExpressions;

namespace MineLaunch;

/// <summary>Instala Fabric / Quilt creando su JSON de versión (heredado de la versión vanilla).</summary>
public static class LoaderInstaller
{
    public static async Task<string> InstallAsync(
        string root, string loader, string mc, string loaderVersion, CancellationToken ct)
    {
        string meta = loader == "fabric" ? "https://meta.fabricmc.net/v2" : "https://meta.quiltmc.org/v3";
        if (loader != "fabric" && loader != "quilt")
            throw new Exception("Solo se pueden instalar Fabric y Quilt automáticamente.");

        if (string.IsNullOrEmpty(loaderVersion))
        {
            var arr = JsonNode.Parse(await MojangApi.Http.GetStringAsync($"{meta}/versions/loader/{mc}", ct)).AsArray();
            if (arr.Count == 0) throw new Exception($"{loader} no tiene soporte para Minecraft {mc}.");

            JsonNode pick = null;
            foreach (var e in arr)
            {
                var stable = (bool?)e["loader"]?["stable"];
                string ver = (string)e["loader"]?["version"] ?? "";
                if (stable == true || (stable == null && !ver.Contains('-'))) { pick = e; break; }
            }
            pick ??= arr[0];
            loaderVersion = (string)pick["loader"]["version"];
        }

        string text = await MojangApi.Http.GetStringAsync(
            $"{meta}/versions/loader/{mc}/{loaderVersion}/profile/json", ct);
        string id = (string)JsonNode.Parse(text)["id"];

        string dest = Path.Combine(root, "versions", id, id + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        File.WriteAllText(dest, text);
        return id;
    }

    /// <summary>"fabric-loader-0.15.11-1.20.1" / "1.20.1-forge-47.2.0" / "neoforge-21.1.50" > "1.20.1" / "1.21.1".</summary>
    public static string McVersionOf(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "";
        id = id.Trim();

        var m = Regex.Match(id, @"^(?:fabric|quilt)-loader-[^-]+(?:-beta\.\d+)?-(.+)$");
        if (m.Success) return m.Groups[1].Value;

        m = Regex.Match(id, @"^(\d+(?:\.\d+)+)-forge", RegexOptions.IgnoreCase);
        if (m.Success) return m.Groups[1].Value;

        m = Regex.Match(id, @"^neoforge-(\d+)\.(\d+)\.", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            int a = int.Parse(m.Groups[1].Value);
            string b = m.Groups[2].Value;
            if (a >= 25) return $"{a}.{b}";                 // numeracion nueva por anio (26.x)
            return b == "0" ? $"1.{a}" : $"1.{a}.{b}";
        }
        return id;
    }

    public static string LoaderOf(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        id = id.ToLowerInvariant();
        if (id.StartsWith("fabric-loader")) return "fabric";
        if (id.StartsWith("quilt-loader")) return "quilt";
        if (id.Contains("neoforge")) return "neoforge";
        if (id.Contains("forge")) return "forge";
        return null;
    }

    // ------------------------------------------------------------------
    //  Forge / NeoForge: se ejecuta el instalador oficial en modo --installClient
    //  sobre la carpeta de datos del launcher (misma estructura versions/libraries).
    // ------------------------------------------------------------------

    /// <summary>Versiones de Forge/NeoForge para una version de Minecraft (la mas nueva primero).</summary>
    public static async Task<List<(string Maven, string Label)>> ListForgeAsync(string kind, string mc, CancellationToken ct)
    {
        var res = new List<(string, string)>();
        if (string.IsNullOrWhiteSpace(mc)) return res;

        if (kind == "forge")
        {
            string xml = await MojangApi.Http.GetStringAsync(
                "https://maven.minecraftforge.net/net/minecraftforge/forge/maven-metadata.xml", ct);
            var all = XDocument.Parse(xml).Descendants("version").Select(e => e.Value).ToList();

            string recommended = null;
            try
            {
                var pj = JsonNode.Parse(await MojangApi.Http.GetStringAsync(
                    "https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json", ct));
                recommended = (string)pj["promos"]?[mc + "-recommended"];
            }
            catch { }

            foreach (var v in all.Where(v => v.StartsWith(mc + "-")).Reverse())
            {
                string lv = v.Substring(mc.Length + 1);
                res.Add((v, lv == recommended || lv.StartsWith((recommended ?? "\0") + "-") ? lv + "  (recomendada)" : lv));
            }
        }
        else
        {
            string xml = await MojangApi.Http.GetStringAsync(
                "https://maven.neoforged.net/releases/net/neoforged/neoforge/maven-metadata.xml", ct);
            var all = XDocument.Parse(xml).Descendants("version").Select(e => e.Value).ToList();

            string r = mc.StartsWith("1.") ? mc.Substring(2) : mc;
            if (!r.Contains('.')) r += ".0";
            string prefix = r + ".";
            foreach (var v in all.Where(v => v.StartsWith(prefix)).Reverse())
                res.Add((v, v));
        }
        return res;
    }

    /// <summary>Instala Forge o NeoForge y devuelve el id de la version creada (p. ej. 1.20.1-forge-47.2.0).</summary>
    public static async Task<string> InstallForgeAsync(
        string root, string kind, string mc, string mavenVersion, Action<string> log, CancellationToken ct)
    {
        Directory.CreateDirectory(root);

        log($"Preparando Minecraft {mc}...");
        int javaMajor = await GameLauncher.EnsureVanillaAsync(root, mc, log, ct);

        string url = kind == "forge"
            ? $"https://maven.minecraftforge.net/net/minecraftforge/forge/{mavenVersion}/forge-{mavenVersion}-installer.jar"
            : $"https://maven.neoforged.net/releases/net/neoforged/neoforge/{mavenVersion}/neoforge-{mavenVersion}-installer.jar";

        string installer = Path.Combine(root, "installers", Path.GetFileName(url));
        if (!File.Exists(installer))
        {
            log("Descargando instalador: " + Path.GetFileName(url));
            await MojangApi.DownloadAsync(url, installer, null, ct);
        }

        // El instalador exige que exista launcher_profiles.json en la carpeta de destino
        string profiles = Path.Combine(root, "launcher_profiles.json");
        if (!File.Exists(profiles))
            File.WriteAllText(profiles, "{\"profiles\":{},\"version\":3}");

        var javas = JavaFinder.FindAll();
        var java = JavaFinder.Pick(javas, javaMajor) ?? javas.LastOrDefault();
        if (java == null)
            throw new Exception($"No encontre Java {javaMajor} para ejecutar el instalador. Instalalo (p. ej. Temurin {javaMajor}).");
        log($"Java: {java}");

        string vdir = Path.Combine(root, "versions");
        var before = Directory.Exists(vdir)
            ? Directory.GetDirectories(vdir).Select(d => Path.GetFileName(d)).ToHashSet()
            : new HashSet<string>();

        var psi = new ProcessStartInfo(java.Path)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.ArgumentList.Add("-jar");
        psi.ArgumentList.Add(installer);
        psi.ArgumentList.Add("--installClient");
        psi.ArgumentList.Add(root);

        log("Ejecutando el instalador (puede tardar unos minutos)...");
        using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        proc.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log(e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log(e.Data); };
        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        using (ct.Register(() => { try { proc.Kill(true); } catch { } }))
        {
            await proc.WaitForExitAsync(CancellationToken.None);
        }
        proc.WaitForExit();   // vacia las lecturas asincronas de la salida
        ct.ThrowIfCancellationRequested();

        if (proc.ExitCode != 0)
            throw new Exception($"El instalador termino con error (codigo {proc.ExitCode}). Revisa el registro.");

        // La version nueva es la carpeta que no existia antes
        string id = null;
        if (Directory.Exists(vdir))
        {
            var created = Directory.GetDirectories(vdir)
                .Select(d => Path.GetFileName(d))
                .Where(n => !before.Contains(n) && File.Exists(Path.Combine(vdir, n, n + ".json")))
                .ToList();
            id = created.FirstOrDefault();

            if (id == null)   // ya estaba instalada: buscar por nombre
            {
                string key = kind == "forge" ? "forge" : "neoforge";
                string ver = kind == "forge" ? mavenVersion.Substring(mc.Length + 1) : mavenVersion;
                id = Directory.GetDirectories(vdir)
                    .Select(d => Path.GetFileName(d))
                    .FirstOrDefault(n => n.Contains(key, StringComparison.OrdinalIgnoreCase) &&
                                         n.Contains(ver.Split('-')[0]) &&
                                         File.Exists(Path.Combine(vdir, n, n + ".json")));
            }
        }
        if (id == null) throw new Exception("El instalador termino, pero no encuentro la version creada.");

        log("Listo: " + id);
        return id;
    }

    public static string ProfileVersionId(Profile p) =>
        p.UseCustomJar ? Path.GetFileNameWithoutExtension(p.JarPath ?? "") : p.VersionId;
}
