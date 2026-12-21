using System.Text.Json;

namespace MineLaunch;

/// <summary>Un perfil = una "instalación" con su propia carpeta de guardado.</summary>
public class Profile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Nuevo perfil";
    public string Username { get; set; } = "Jugador";

    /// <summary>"" = por defecto; "builtin:xxx" o "file:nombre.png" (ver ProfileIcons).</summary>
    public string IconKey { get; set; } = "";

    /// <summary>false = versión oficial de Mojang (se descarga). true = tu propio .jar.</summary>
    public bool UseCustomJar { get; set; }
    public string VersionId { get; set; } = "";

    // Modo ".jar propio"
    public string JarPath { get; set; } = "";
    public string LibsDir { get; set; } = "";      // carpeta con librerías .jar extra (opcional)
    public string NativesDir { get; set; } = "";   // carpeta con .dll nativas (opcional)
    public string MainClass { get; set; } = "";    // vacío = se lee del MANIFEST del jar

    /// <summary>Carpeta donde el juego guarda mundos, mods, config, capturas, etc. (--gameDir)</summary>
    public string GameDir { get; set; } = "";

    public string JavaPath { get; set; } = "";     // vacío = automático
    public int RamMb { get; set; } = 2048;
    public string JvmArgs { get; set; } = "";

    public override string ToString() => Name;
}

public class Settings
{
    /// <summary>Carpeta compartida con versiones, librerías y recursos descargados.</summary>
    public string RootDir { get; set; } = Path.Combine(Config.AppDir, "data");
    public List<Profile> Profiles { get; set; } = new();
    public string LastProfileId { get; set; } = "";
    public List<ServerProfile> Servers { get; set; } = new();
    /// <summary>Clave gratuita de la API de CurseForge (console.curseforge.com).</summary>
    public string CurseForgeKey { get; set; } = "";
}

/// <summary>Un servidor de Minecraft guardado (jar, carpeta, RAM...).</summary>
public class ServerProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Servidor";
    public string JarPath { get; set; } = "";
    public string WorkDir { get; set; } = "";
    public string JavaPath { get; set; } = "";     // vacio = automatico
    public int JavaMajor { get; set; }             // 0 = desconocido
    public int MinRamMb { get; set; } = 1024;
    public int MaxRamMb { get; set; } = 2048;
    public bool NoGui { get; set; } = true;
    public bool AcceptEula { get; set; }
    public string JvmArgs { get; set; } = "";
    public string ServerArgs { get; set; } = "";

    public override string ToString() => Name;
}

public static class Config
{
    public static readonly string AppDir = InitAppDir();

    static string InitAppDir()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, ".minelaunch");
        var old = Path.Combine(appData, ".mclauncher");   // nombre de la versión anterior
        try
        {
            if (!Directory.Exists(dir) && Directory.Exists(old)) Directory.Move(old, dir);
        }
        catch { }
        return dir;
    }

    static string FilePath => Path.Combine(AppDir, "settings.json");
    static readonly JsonSerializerOptions Opts = new() { WriteIndented = true, TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver() };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var st = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
                // Migración desde la carpeta antigua (.mclauncher > .minelaunch)
                if (st.RootDir != null) st.RootDir = st.RootDir.Replace(".mclauncher", ".minelaunch");
                foreach (var p in st.Profiles)
                    if (p.GameDir != null) p.GameDir = p.GameDir.Replace(".mclauncher", ".minelaunch");
                return st;
            }
        }
        catch { }
        return new Settings();
    }

    public static void Save(Settings s)
    {
        Directory.CreateDirectory(AppDir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(s, Opts));
    }
}
