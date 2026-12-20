using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace MineLaunch;

public record DlItem(string Url, string Dest, string Sha1);

public class LibEntry
{
    public string Name, Key, RelPath, Url, Sha1, FullPath;
    public bool Native;
    public List<string> Exclude = new();
}

public class VersionData
{
    public string Id, MainClass, LegacyArgs;
    public string AssetIndexId, AssetIndexUrl, AssetIndexSha1;
    public string JarId, ClientUrl, ClientSha1;
    public int JavaMajor;
    public bool Inherits;
    public List<JsonNode> Libraries = new();
    public List<JsonNode> JvmArgs = new();
    public List<JsonNode> GameArgs = new();
}

/// <summary>
/// Prepara todo lo necesario (descargas, nativas, classpath, argumentos) y devuelve el
/// ProcessStartInfo listo para arrancar Minecraft con --gameDir = la carpeta elegida.
/// </summary>
public static class GameLauncher
{
    // ------------------------- Punto de entrada -------------------------

    public static async Task<ProcessStartInfo> PrepareAsync(
        Profile p, Settings s, Action<string> log, Action<int, string> progress, CancellationToken ct)
    {
        string root = s.RootDir;
        Directory.CreateDirectory(root);

        if (string.IsNullOrWhiteSpace(p.GameDir))
            throw new Exception("Este perfil no tiene carpeta de juego. Edita el perfil y elige una.");
        string gameDir = Path.GetFullPath(p.GameDir);
        Directory.CreateDirectory(gameDir);

        string user = string.IsNullOrWhiteSpace(p.Username) ? "Jugador" : p.Username.Trim();
        string uuid = OfflineUuid(user);
        string libRoot = Path.Combine(root, "libraries");

        // ¿Modo datos (JSON de versión) o jar suelto?
        string id, jsonPath = null;
        bool hasJson;
        if (!p.UseCustomJar)
        {
            if (string.IsNullOrWhiteSpace(p.VersionId))
                throw new Exception("Elige una versión de Minecraft en el perfil.");
            id = p.VersionId.Trim();
            hasJson = true;
        }
        else
        {
            if (!File.Exists(p.JarPath))
                throw new Exception("No se encuentra el .jar: " + p.JarPath);
            id = Path.GetFileNameWithoutExtension(p.JarPath);
            var j = Path.ChangeExtension(p.JarPath, ".json");
            hasJson = File.Exists(j);
            if (hasJson) jsonPath = j;
            else
            {
                // Jar suelto cuyo nombre es una versión oficial (p. ej. 15w14a.jar): usar el JSON de Mojang
                try
                {
                    var vs = await MojangApi.ListVersionsAsync(ct);
                    if (vs.Any(x => x.Id == id))
                    {
                        hasJson = true;
                        log($"'{id}' es una versión oficial: uso su JSON de Mojang (librerías, nativas y recursos) con tu .jar.");
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch { }
            }
        }

        var classpath = new List<string>();
        string mainClass, natives, assetsRoot, gameAssets;
        int requiredJava = 8;
        List<string> jvmArgs, gameArgs;
        string assetIndexName = "legacy";
        Dictionary<string, string> ph; // placeholders

        if (hasJson)
        {
            // -- Versión con JSON (vanilla, Fabric, Forge moderno, etc.) --
            progress(0, "Leyendo versión...");
            var v = await LoadAsync(root, id, jsonPath, ct);
            if (string.IsNullOrEmpty(v.MainClass))
                throw new Exception("El JSON de la versión no tiene mainClass.");
            mainClass = v.MainClass;
            if (v.JavaMajor > 0) requiredJava = v.JavaMajor;

            // Jar principal
            string mainJar;
            if (p.UseCustomJar && !v.Inherits)
            {
                mainJar = p.JarPath;
            }
            else
            {
                mainJar = Path.Combine(root, "versions", v.JarId, v.JarId + ".jar");
                bool need = !File.Exists(mainJar) ||
                            (!string.IsNullOrEmpty(v.ClientSha1) && !MojangApi.Sha1Matches(mainJar, v.ClientSha1));
                if (need)
                {
                    if (string.IsNullOrEmpty(v.ClientUrl))
                        throw new Exception($"Falta el jar de la versión {v.JarId} y no hay URL para descargarlo.");
                    log($"Descargando {v.JarId}.jar...");
                    progress(0, $"Descargando {v.JarId}.jar...");
                    await MojangApi.DownloadAsync(v.ClientUrl, mainJar, v.ClientSha1, ct);
                }
            }

            // Librerías
            var libs = ResolveLibs(v.Libraries, root);
            var todo = new List<DlItem>();
            foreach (var l in libs)
            {
                bool ok = File.Exists(l.FullPath) &&
                          (string.IsNullOrEmpty(l.Sha1) || MojangApi.Sha1Matches(l.FullPath, l.Sha1));
                if (ok) continue;
                if (string.IsNullOrEmpty(l.Url))
                {
                    log($"AVISO: falta la librería {l.Name} y no tiene URL (¿la crea un instalador de Forge?).");
                    continue;
                }
                todo.Add(new DlItem(l.Url, l.FullPath, l.Sha1));
            }
            await ParallelDownloadAsync(todo, "Librerías", progress, ct);

            // Nativas
            natives = !string.IsNullOrWhiteSpace(p.NativesDir)
                ? p.NativesDir
                : Path.Combine(root, "versions", id, "natives");
            Directory.CreateDirectory(natives);
            foreach (var l in libs.Where(x => x.Native && File.Exists(x.FullPath)))
                ExtractNatives(l.FullPath, natives, l.Exclude);

            foreach (var l in libs.Where(x => !x.Native && File.Exists(x.FullPath)))
                classpath.Add(l.FullPath);
            if (!string.IsNullOrWhiteSpace(p.LibsDir) && Directory.Exists(p.LibsDir))
                classpath.AddRange(Directory.EnumerateFiles(p.LibsDir, "*.jar", SearchOption.AllDirectories));
            classpath.Add(mainJar);

            // Recursos (assets)
            assetsRoot = Path.Combine(root, "assets");
            gameAssets = await EnsureAssetsAsync(root, v, gameDir, log, progress, ct);
            if (!string.IsNullOrEmpty(v.AssetIndexId)) assetIndexName = v.AssetIndexId;

            // Argumentos
            jvmArgs = Flatten(v.JvmArgs);
            gameArgs = v.LegacyArgs != null
                ? v.LegacyArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList()
                : Flatten(v.GameArgs);
            if (!jvmArgs.Any(a => a.Contains("${natives_directory}")))
                jvmArgs.Add("-Djava.library.path=${natives_directory}");
            if (!jvmArgs.Any(a => a.Contains("${classpath}")))
            {
                jvmArgs.Add("-cp");
                jvmArgs.Add("${classpath}");
            }
        }
        else
        {
            // -- Jar suelto: java -cp jar;libs... MainClass --
            progress(0, "Preparando jar...");
            mainClass = p.MainClass?.Trim();
            if (string.IsNullOrEmpty(mainClass)) mainClass = ReadMainClass(p.JarPath);
            if (string.IsNullOrEmpty(mainClass))
                throw new Exception("El .jar no declara Main-Class. Escribe la clase principal en el perfil.");

            classpath.Add(p.JarPath);
            if (!string.IsNullOrWhiteSpace(p.LibsDir) && Directory.Exists(p.LibsDir))
                classpath.AddRange(Directory.EnumerateFiles(p.LibsDir, "*.jar", SearchOption.AllDirectories)
                    .Where(f => !string.Equals(Path.GetFullPath(f), Path.GetFullPath(p.JarPath),
                        StringComparison.OrdinalIgnoreCase)));

            natives = !string.IsNullOrWhiteSpace(p.NativesDir)
                ? p.NativesDir
                : Path.Combine(root, "versions", id, "natives");
            Directory.CreateDirectory(natives);

            assetsRoot = Path.Combine(root, "assets");
            gameAssets = assetsRoot;
            Directory.CreateDirectory(assetsRoot);

            jvmArgs = new List<string> { "-Djava.library.path=${natives_directory}", "-cp", "${classpath}" };
            gameArgs = new List<string>
            {
                "--username", "${auth_player_name}",
                "--version", "${version_name}",
                "--gameDir", "${game_directory}",
                "--assetsDir", "${assets_root}",
                "--accessToken", "${auth_access_token}",
                "--uuid", "${auth_uuid}",
                "--userType", "legacy"
            };
        }

        // Si la clase principal declarada no existe en los jars, probar las habituales
        mainClass = ResolveMainClass(mainClass, classpath, log);

        // Placeholders
        string cp = string.Join(";", classpath);
        ph = new Dictionary<string, string>
        {
            ["auth_player_name"] = user,
            ["version_name"] = id,
            ["game_directory"] = gameDir,
            ["assets_root"] = assetsRoot,
            ["assets_index_name"] = assetIndexName,
            ["auth_uuid"] = uuid,
            ["auth_access_token"] = "0",
            ["auth_session"] = "token:0:" + uuid,
            ["clientid"] = "0",
            ["auth_xuid"] = "0",
            ["user_type"] = "legacy",
            ["version_type"] = "release",
            ["natives_directory"] = natives,
            ["launcher_name"] = "MineLaunch",
            ["launcher_version"] = "1.0",
            ["classpath"] = cp,
            ["classpath_separator"] = ";",
            ["library_directory"] = libRoot,
            ["user_properties"] = "{}",
            ["game_assets"] = gameAssets,
            ["profile_name"] = p.Name
        };

        // Java
        string java = p.JavaPath;
        if (string.IsNullOrWhiteSpace(java))
        {
            progress(0, "Buscando Java...");
            var all = JavaFinder.FindAll();
            var pick = JavaFinder.Pick(all, requiredJava);
            if (pick == null)
                throw new Exception($"No encontré Java {requiredJava} o superior. Instálalo (p. ej. Temurin {requiredJava}) " +
                                    "o elige el java.exe a mano en el perfil.");
            java = pick.Path;
            log($"Java automático: {pick}");
        }
        else if (!File.Exists(java))
        {
            throw new Exception("No existe el java.exe indicado: " + java);
        }

        // Línea de comandos final
        var args = new List<string>
        {
            $"-Xmx{Math.Max(256, p.RamMb)}M",
            $"-Xms{Math.Min(512, Math.Max(256, p.RamMb))}M"
        };
        args.AddRange(SplitArgs(p.JvmArgs));
        args.AddRange(jvmArgs.Select(a => Sub(a, ph)));
        args.Add(mainClass);
        args.AddRange(gameArgs.Select(a => Sub(a, ph)));

        var psi = new ProcessStartInfo(java)
        {
            WorkingDirectory = gameDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        // Windows limita la línea de comandos a ~32k; si se pasa, usamos un @argfile de Java
        if (args.Sum(a => a.Length + 3) > 30000)
        {
            string f = Path.Combine(root, "launch.args");
            File.WriteAllLines(f, args.Select(a => "\"" + a.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""));
            psi.ArgumentList.Add("@" + f);
        }
        else
        {
            foreach (var a in args) psi.ArgumentList.Add(a);
        }

        log($"Carpeta de guardado (--gameDir): {gameDir}");
        log("Comando: \"" + java + "\" " + string.Join(" ",
            psi.ArgumentList.Select(a => a.Length > 160 ? a.Substring(0, 160) + "..." : a)));
        progress(100, "Listo");
        return psi;
    }

    // ------------------------- Versiones -------------------------

    /// <summary>Descarga el json y el jar de una version oficial. Devuelve el Java mayor que pide.</summary>
    public static async Task<int> EnsureVanillaAsync(string root, string mc, Action<string> log, CancellationToken ct)
    {
        var v = await LoadAsync(root, mc, null, ct);
        string jar = Path.Combine(root, "versions", mc, mc + ".jar");
        bool need = !File.Exists(jar) ||
                    (!string.IsNullOrEmpty(v.ClientSha1) && !MojangApi.Sha1Matches(jar, v.ClientSha1));
        if (need)
        {
            if (string.IsNullOrEmpty(v.ClientUrl)) throw new Exception("No hay jar oficial para " + mc);
            log($"Descargando Minecraft {mc}...");
            await MojangApi.DownloadAsync(v.ClientUrl, jar, v.ClientSha1, ct);
        }
        return v.JavaMajor > 0 ? v.JavaMajor : 8;
    }

    static async Task<VersionData> LoadAsync(string root, string id, string jsonPath, CancellationToken ct)
    {
        string path = jsonPath ?? Path.Combine(root, "versions", id, id + ".json");
        if (!File.Exists(path))
        {
            if (jsonPath != null) throw new Exception("No se encuentra " + jsonPath);
            await MojangApi.DownloadVersionJsonAsync(root, id, ct);
        }

        var node = JsonNode.Parse(File.ReadAllText(path)).AsObject();
        var self = FromNode(node, id);

        var inherits = (string)node["inheritsFrom"];
        if (!string.IsNullOrEmpty(inherits))
        {
            var parent = await LoadAsync(root, inherits, null, ct);
            return Merge(parent, self);
        }
        return self;
    }

    static VersionData FromNode(JsonObject n, string id)
    {
        var v = new VersionData { Id = id };
        v.MainClass = (string)n["mainClass"];
        v.LegacyArgs = (string)n["minecraftArguments"];
        v.JavaMajor = (int?)n["javaVersion"]?["majorVersion"] ?? 0;

        var ai = n["assetIndex"];
        if (ai != null)
        {
            v.AssetIndexId = (string)ai["id"];
            v.AssetIndexUrl = (string)ai["url"];
            v.AssetIndexSha1 = (string)ai["sha1"];
        }
        else if (n["assets"] != null)
        {
            v.AssetIndexId = (string)n["assets"];
        }

        v.JarId = (string)n["jar"] ?? id;
        var cl = n["downloads"]?["client"];
        if (cl != null)
        {
            v.ClientUrl = (string)cl["url"];
            v.ClientSha1 = (string)cl["sha1"];
        }

        if (n["libraries"] is JsonArray libs) v.Libraries.AddRange(libs);
        if (n["arguments"] is JsonObject args)
        {
            if (args["jvm"] is JsonArray j) v.JvmArgs.AddRange(j);
            if (args["game"] is JsonArray g) v.GameArgs.AddRange(g);
        }
        return v;
    }

    static VersionData Merge(VersionData p, VersionData c)
    {
        var m = new VersionData
        {
            Id = c.Id,
            Inherits = true,
            MainClass = c.MainClass ?? p.MainClass,
            LegacyArgs = c.LegacyArgs ?? p.LegacyArgs,
            AssetIndexId = c.AssetIndexId ?? p.AssetIndexId,
            AssetIndexUrl = c.AssetIndexUrl ?? p.AssetIndexUrl,
            AssetIndexSha1 = c.AssetIndexSha1 ?? p.AssetIndexSha1,
            JarId = c.JarId != c.Id ? c.JarId : p.JarId,
            ClientUrl = c.ClientUrl ?? p.ClientUrl,
            ClientSha1 = c.ClientSha1 ?? p.ClientSha1,
            JavaMajor = Math.Max(c.JavaMajor, p.JavaMajor)
        };
        m.Libraries.AddRange(c.Libraries);   // primero las del hijo (tienen prioridad al deduplicar)
        m.Libraries.AddRange(p.Libraries);
        m.JvmArgs.AddRange(p.JvmArgs);
        m.JvmArgs.AddRange(c.JvmArgs);
        m.GameArgs.AddRange(p.GameArgs);
        m.GameArgs.AddRange(c.GameArgs);
        return m;
    }

    // ------------------------- Librerías -------------------------

    static List<LibEntry> ResolveLibs(List<JsonNode> libs, string root)
    {
        var result = new List<LibEntry>();
        var seen = new HashSet<string>();
        string libRoot = Path.Combine(root, "libraries");

        void Add(LibEntry e)
        {
            if (!seen.Add(e.Key)) return;
            e.FullPath = Path.Combine(libRoot, e.RelPath.Replace('/', Path.DirectorySeparatorChar));
            result.Add(e);
        }

        foreach (var lib in libs)
        {
            if (!RulesAllow(lib["rules"])) continue;

            string name = (string)lib["name"] ?? "";
            string baseKey = MavenKey(name);
            var dl = lib["downloads"];
            var natives = lib["natives"]?["windows"];

            var art = dl?["artifact"];
            if (art != null)
            {
                Add(new LibEntry
                {
                    Name = name,
                    Key = baseKey,
                    RelPath = (string)art["path"] ?? MavenPath(name),
                    Url = (string)art["url"],
                    Sha1 = (string)art["sha1"]
                });
            }
            else if (dl == null && natives == null)
            {
                // Estilo Fabric / Forge antiguo: solo "name" y opcionalmente "url" de un repo Maven
                string rel = MavenPath(name);
                string baseUrl = (string)lib["url"] ?? "https://libraries.minecraft.net/";
                if (!baseUrl.EndsWith("/")) baseUrl += "/";
                Add(new LibEntry { Name = name, Key = baseKey, RelPath = rel, Url = baseUrl + rel });
            }

            if (natives != null)
            {
                string cls = ((string)natives).Replace("${arch}", Environment.Is64BitOperatingSystem ? "64" : "32");
                var c = dl?["classifiers"]?[cls];
                if (c != null)
                {
                    var e = new LibEntry
                    {
                        Name = name + ":" + cls,
                        Key = baseKey + ":" + cls,
                        RelPath = (string)c["path"],
                        Url = (string)c["url"],
                        Sha1 = (string)c["sha1"],
                        Native = true
                    };
                    if (lib["extract"]?["exclude"] is JsonArray ex)
                        foreach (var x in ex) e.Exclude.Add((string)x);
                    Add(e);
                }
            }
        }
        return result;
    }

    static string MavenKey(string name)
    {
        var parts = name.Split(':');
        if (parts.Length < 3) return name;
        return parts[0] + ":" + parts[1] + (parts.Length > 3 ? ":" + parts[3].Split('@')[0] : "");
    }

    static string MavenPath(string name)
    {
        var parts = name.Split(':');
        if (parts.Length < 3) return name.Replace(':', '/') + ".jar";
        string group = parts[0].Replace('.', '/');
        string art = parts[1];
        string ver = parts[2].Split('@')[0];
        string cls = parts.Length > 3 ? "-" + parts[3].Split('@')[0] : "";
        return $"{group}/{art}/{ver}/{art}-{ver}{cls}.jar";
    }

    static bool RulesAllow(JsonNode rules)
    {
        if (rules is not JsonArray arr || arr.Count == 0) return true;
        bool allowed = false;
        foreach (var r in arr)
        {
            bool applies = true;
            if (r["features"] != null) applies = false;   // demo, resolución personalizada, etc. > no aplican

            var os = r["os"];
            if (os != null)
            {
                var n = (string)os["name"];
                if (n != null && n != "windows") applies = false;

                var a = (string)os["arch"];
                if (a != null)
                {
                    var arch = RuntimeInformation.OSArchitecture;
                    if (a == "x86" && arch != Architecture.X86) applies = false;
                    if (a == "arm64" && arch != Architecture.Arm64) applies = false;
                }
            }
            if (applies) allowed = (string)r["action"] == "allow";
        }
        return allowed;
    }

    static List<string> Flatten(List<JsonNode> items)
    {
        var r = new List<string>();
        foreach (var it in items)
        {
            if (it is JsonValue)
            {
                r.Add((string)it);
            }
            else if (it is JsonObject o)
            {
                if (!RulesAllow(o["rules"])) continue;
                var val = o["value"];
                if (val is JsonArray a)
                {
                    foreach (var x in a) r.Add((string)x);
                }
                else if (val != null)
                {
                    r.Add((string)val);
                }
            }
        }
        return r;
    }

    static void ExtractNatives(string jar, string dir, List<string> exclude)
    {
        try
        {
            using var zip = ZipFile.OpenRead(jar);
            foreach (var e in zip.Entries)
            {
                if (string.IsNullOrEmpty(e.Name)) continue;
                if (exclude.Any(x => e.FullName.StartsWith(x, StringComparison.Ordinal))) continue;
                try { e.ExtractToFile(Path.Combine(dir, e.Name), true); } catch { /* en uso: ya está extraída */ }
            }
        }
        catch { }
    }

    // ------------------------- Recursos (assets) -------------------------

    static async Task<string> EnsureAssetsAsync(
        string root, VersionData v, string gameDir, Action<string> log,
        Action<int, string> progress, CancellationToken ct)
    {
        string assetsDir = Path.Combine(root, "assets");
        if (string.IsNullOrEmpty(v.AssetIndexId)) return assetsDir;

        string idx = Path.Combine(assetsDir, "indexes", v.AssetIndexId + ".json");
        if (!File.Exists(idx))
        {
            if (string.IsNullOrEmpty(v.AssetIndexUrl))
            {
                // Versiones antiguas/hechas a mano (assets "legacy" sin indice): se sigue sin recursos
                log($"AVISO: no hay indice de recursos '{v.AssetIndexId}'; el juego arrancara sin sonidos/idiomas descargados.");
                return assetsDir;
            }
            progress(0, "Descargando índice de recursos...");
            await MojangApi.DownloadAsync(v.AssetIndexUrl, idx, v.AssetIndexSha1, ct);
        }

        var doc = JsonNode.Parse(File.ReadAllText(idx)).AsObject();
        bool virt = (bool?)doc["virtual"] ?? false;
        bool map = (bool?)doc["map_to_resources"] ?? false;
        var objs = doc["objects"].AsObject();

        var todo = new List<DlItem>();
        foreach (var kv in objs)
        {
            string hash = (string)kv.Value["hash"];
            string sub = hash.Substring(0, 2);
            string dest = Path.Combine(assetsDir, "objects", sub, hash);
            if (!File.Exists(dest))
                todo.Add(new DlItem($"https://resources.download.minecraft.net/{sub}/{hash}", dest, null));
        }
        if (todo.Count > 0) log($"Descargando {todo.Count} recursos (sonidos, idiomas...) - solo la primera vez.");
        await ParallelDownloadAsync(todo, "Recursos", progress, ct);

        string result = assetsDir;
        if (virt || map)
        {
            string virtDir = Path.Combine(assetsDir, "virtual", v.AssetIndexId);
            foreach (var kv in objs)
            {
                string hash = (string)kv.Value["hash"];
                string src = Path.Combine(assetsDir, "objects", hash.Substring(0, 2), hash);
                string rel = kv.Key.Replace('/', Path.DirectorySeparatorChar);

                if (virt) CopyIfMissing(src, Path.Combine(virtDir, rel));
                if (map) CopyIfMissing(src, Path.Combine(gameDir, "resources", rel));
            }
            if (virt) result = virtDir;
        }
        return result;
    }

    static void CopyIfMissing(string src, string dest)
    {
        try
        {
            if (File.Exists(dest) || !File.Exists(src)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(src, dest);
        }
        catch { }
    }

    public static async Task ParallelDownloadAsync(
        List<DlItem> items, string label, Action<int, string> progress, CancellationToken ct)
    {
        if (items.Count == 0) return;
        int done = 0;
        using var sem = new SemaphoreSlim(12);

        var tasks = items.Select(async it =>
        {
            await sem.WaitAsync(ct);
            try { await MojangApi.DownloadAsync(it.Url, it.Dest, it.Sha1, ct); }
            finally { sem.Release(); }
            int d = Interlocked.Increment(ref done);
            progress(d * 100 / items.Count, $"{label}: {d}/{items.Count}");
        }).ToList();

        await Task.WhenAll(tasks);
    }

    // ------------------------- Utilidades -------------------------

    static string ResolveMainClass(string declared, List<string> cp, Action<string> log)
    {
        if (ClassExists(cp, declared)) return declared;
        foreach (var c in new[] { "net.minecraft.client.main.Main", "net.minecraft.client.Main", "net.minecraft.client.Minecraft" })
        {
            if (c != declared && ClassExists(cp, c))
            {
                log($"AVISO: la clase principal '{declared}' no está en los jars; uso '{c}'.");
                return c;
            }
        }
        log($"AVISO: '{declared}' no se encontró en ningún jar del classpath. Revisa el .jar/.json o la clase principal del perfil.");
        return declared;
    }

    static bool ClassExists(List<string> cp, string cls)
    {
        string entry = cls.Replace('.', '/') + ".class";
        foreach (var j in cp)
        {
            try
            {
                using var z = ZipFile.OpenRead(j);
                if (z.GetEntry(entry) != null) return true;
            }
            catch { }
        }
        return false;
    }

    static string Sub(string s, Dictionary<string, string> d)
    {
        foreach (var kv in d) s = s.Replace("${" + kv.Key + "}", kv.Value);
        return s;
    }

    static string OfflineUuid(string name)
    {
        var h = MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:" + name));
        h[6] = (byte)((h[6] & 0x0f) | 0x30);
        h[8] = (byte)((h[8] & 0x3f) | 0x80);
        return Convert.ToHexString(h).ToLowerInvariant();
    }

    static string ReadMainClass(string jar)
    {
        try
        {
            using var zip = ZipFile.OpenRead(jar);
            var e = zip.GetEntry("META-INF/MANIFEST.MF");
            if (e == null) return null;
            using var sr = new StreamReader(e.Open());
            string line;
            while ((line = sr.ReadLine()) != null)
                if (line.StartsWith("Main-Class:", StringComparison.OrdinalIgnoreCase))
                    return line.Substring(11).Trim();
        }
        catch { }
        return null;
    }

    /// <summary>Divide una línea de argumentos respetando comillas dobles.</summary>
    public static List<string> SplitArgs(string s)
    {
        var res = new List<string>();
        if (string.IsNullOrWhiteSpace(s)) return res;
        var cur = new StringBuilder();
        bool inQ = false;
        foreach (char c in s)
        {
            if (c == '"') { inQ = !inQ; continue; }
            if (char.IsWhiteSpace(c) && !inQ)
            {
                if (cur.Length > 0) { res.Add(cur.ToString()); cur.Clear(); }
            }
            else cur.Append(c);
        }
        if (cur.Length > 0) res.Add(cur.ToString());
        return res;
    }
}
