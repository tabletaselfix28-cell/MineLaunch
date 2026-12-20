using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MineLaunch;

/// <summary>
/// Crea una version "a mano" para un .jar antiguo (alpha/beta/indev...): genera su .json con las
/// librerias de LaunchWrapper + LWJGL 2 y copia el .jar a la carpeta de versiones.
/// </summary>
public class LegacyVersionForm : Form
{
    readonly Settings _s;
    readonly Action<Profile> _onNewProfile;

    readonly TextBox _id = new() { Text = "a1.2.6" };
    readonly ComboBox _type = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly TextBox _date = new() { Text = "2010-12-03T00:00:00+00:00" };
    readonly TextBox _main = new() { Text = "net.minecraft.launchwrapper.Launch" };
    readonly TextBox _tweak = new() { Text = "net.minecraft.launchwrapper.AlphaVanillaTweaker" };
    readonly TextBox _assets = new() { Text = "legacy" };
    readonly TextBox _jar = new() { PlaceholderText = "opcional: el .jar del juego" };
    readonly CheckBox _profile = new() { Text = "Crear tambien un perfil para jugarla", AutoSize = true, Checked = true };
    readonly TextBox _preview = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = false,
        Dock = DockStyle.Fill
    };

    public LegacyVersionForm(Settings s, Action<Profile> onNewProfile)
    {
        _s = s;
        _onNewProfile = onNewProfile;

        Text = "Crear version desde .jar";
        Icon = Program.AppIcon;
        ClientSize = new Size(1300, 900);
        MinimumSize = new Size(1000, 700);
        StartPosition = FormStartPosition.CenterParent;

        _type.Items.AddRange(new object[] { "old_alpha", "old_beta", "release", "snapshot" });
        _type.SelectedIndex = 0;

        var g = new FormGrid();
        g.Row("ID de la version", _id);
        g.Row("Tipo", _type);
        g.Row("Fecha (releaseTime)", _date);
        g.Row("Clase principal", _main);
        g.Row("Tweak class (opc.)", _tweak);
        g.Row("Recursos (assets)", _assets);
        g.Row("Archivo .jar", _jar, FormGrid.Browse(this, _jar, false, "JAR de Minecraft|*.jar|Todos|*.*"));
        g.Full(_profile);

        var preview = new Button { Text = "Vista previa" };
        var save = new Button { Text = "Guardar version", Tag = "primary" };
        var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        row.Controls.Add(preview);
        row.Controls.Add(save);

        var note = new Label
        {
            Text = "Sirve para .jar de Alpha/Beta que no existen en el catalogo de Mojang. Necesita Java 8.\n" +
                   "La version queda en la carpeta de versiones y aparece al crear un perfil.",
            Dock = DockStyle.Top,
            Height = 70,
            Tag = "muted"
        };

        var holder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10) };
        holder.Controls.Add(_preview);
        holder.Controls.Add(row);
        holder.Controls.Add(note);
        holder.Controls.Add(g.Table);
        Controls.Add(holder);

        preview.Click += (_, _) => UpdatePreview();
        save.Click += (_, _) => Save();
        _type.SelectedIndexChanged += (_, _) => UpdatePreview();
        UpdatePreview();

        Theme.Apply(this);
        _preview.Font = Theme.Body;
    }

    // ---------- JSON ----------

    static JsonObject Lib(string name)
    {
        var p = name.Split(':');
        string path = $"{p[0].Replace('.', '/')}/{p[1]}/{p[2]}/{p[1]}-{p[2]}.jar";
        return new JsonObject
        {
            ["name"] = name,
            ["downloads"] = new JsonObject
            {
                ["artifact"] = new JsonObject
                {
                    ["path"] = path,
                    ["url"] = "https://libraries.minecraft.net/" + path
                }
            }
        };
    }

    static JsonObject NativeLib(string name)
    {
        var p = name.Split(':');
        string baseDir = $"{p[0].Replace('.', '/')}/{p[1]}/{p[2]}/{p[1]}-{p[2]}";

        JsonObject Cls(string os)
        {
            string path = $"{baseDir}-natives-{os}.jar";
            return new JsonObject { ["path"] = path, ["url"] = "https://libraries.minecraft.net/" + path };
        }

        return new JsonObject
        {
            ["name"] = name,
            ["natives"] = new JsonObject
            {
                ["linux"] = "natives-linux",
                ["osx"] = "natives-osx",
                ["windows"] = "natives-windows"
            },
            ["extract"] = new JsonObject { ["exclude"] = new JsonArray { "META-INF/" } },
            ["downloads"] = new JsonObject
            {
                ["classifiers"] = new JsonObject
                {
                    ["natives-windows"] = Cls("windows"),
                    ["natives-linux"] = Cls("linux"),
                    ["natives-osx"] = Cls("osx")
                }
            }
        };
    }

    JsonObject Build()
    {
        string id = _id.Text.Trim();
        string tweak = _tweak.Text.Trim();
        string args = "${auth_player_name} ${auth_session} --gameDir ${game_directory} --assetsDir ${game_assets}" +
                      (tweak.Length > 0 ? " --tweakClass " + tweak : "");

        // Sin sha1/size a proposito: son opcionales y asi una descarga nunca falla por un hash mal copiado.
        var libs = new JsonArray
        {
            Lib("net.minecraft:launchwrapper:1.5"),
            Lib("net.sf.jopt-simple:jopt-simple:4.5"),
            Lib("org.ow2.asm:asm-all:4.1"),
            Lib("org.lwjgl.lwjgl:lwjgl:2.9.0"),
            Lib("org.lwjgl.lwjgl:lwjgl_util:2.9.0"),
            NativeLib("org.lwjgl.lwjgl:lwjgl-platform:2.9.0"),
            Lib("net.java.jinput:jinput:2.0.5"),
            Lib("net.java.jutils:jutils:1.0.0"),
            NativeLib("net.java.jinput:jinput-platform:2.0.5")
        };

        return new JsonObject
        {
            ["id"] = id,
            ["type"] = _type.SelectedItem as string ?? "old_alpha",
            ["time"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "+00:00",
            ["releaseTime"] = _date.Text.Trim(),
            ["minimumLauncherVersion"] = 4,
            ["mainClass"] = _main.Text.Trim(),
            ["minecraftArguments"] = args,
            ["assets"] = _assets.Text.Trim(),
            ["javaVersion"] = new JsonObject { ["component"] = "jre-legacy", ["majorVersion"] = 8 },
            ["libraries"] = libs
        };
    }

    void UpdatePreview()
    {
        _preview.Text = Build().ToJsonString(new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver() })
            .Replace("\n", "\r\n");
    }

    void Save()
    {
        string id = _id.Text.Trim();
        if (id.Length == 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            MessageBox.Show(this, "Escribe un ID de version valido (sin caracteres especiales).", "MineLaunch");
            return;
        }
        string jar = _jar.Text.Trim();
        if (jar.Length > 0 && !File.Exists(jar))
        {
            MessageBox.Show(this, "El archivo .jar no existe.", "MineLaunch");
            return;
        }

        try
        {
            string dir = Path.Combine(_s.RootDir, "versions", id);
            Directory.CreateDirectory(dir);
            string json = Path.Combine(dir, id + ".json");
            File.WriteAllText(json, Build().ToJsonString(new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver() }));
            if (jar.Length > 0) File.Copy(jar, Path.Combine(dir, id + ".jar"), true);

            if (_profile.Checked)
            {
                var p = new Profile { Name = id, VersionId = id, RamMb = 1024 };
                p.GameDir = Path.Combine(_s.RootDir, "instances", id);
                _onNewProfile(p);
            }

            string extra = jar.Length == 0
                ? "\n\nAun falta el .jar: copialo como\n" + Path.Combine(dir, id + ".jar")
                : "";
            MessageBox.Show(this, "Version guardada en:\n" + dir + extra, "MineLaunch");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "No se pudo guardar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
