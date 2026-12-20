using System.Text;
using System.Text.RegularExpressions;

namespace MineLaunch;

/// <summary>Editor visual de server.properties (conserva comentarios y claves que no conoce).</summary>
public class ServerPropertiesForm : Form
{
    record Prop(string Key, string Label, string Kind, string Default, string[] Choices = null);

    static readonly Prop[] Props =
    {
        new("motd", "Mensaje (MOTD)", "text", "A Minecraft Server"),
        new("server-port", "Puerto", "int", "25565"),
        new("max-players", "Jugadores maximos", "int", "20"),
        new("gamemode", "Modo de juego", "choice", "survival", new[] { "survival", "creative", "adventure", "spectator" }),
        new("difficulty", "Dificultad", "choice", "easy", new[] { "peaceful", "easy", "normal", "hard" }),
        new("online-mode", "Modo online (cuentas premium)", "bool", "true"),
        new("pvp", "PvP", "bool", "true"),
        new("allow-flight", "Permitir volar", "bool", "false"),
        new("white-list", "Lista blanca", "bool", "false"),
        new("enable-command-block", "Bloques de comandos", "bool", "false"),
        new("hardcore", "Hardcore", "bool", "false"),
        new("view-distance", "Distancia de render", "int", "10"),
        new("spawn-protection", "Proteccion del spawn", "int", "16"),
        new("level-name", "Nombre del mundo", "text", "world"),
        new("level-seed", "Semilla del mundo", "text", ""),
    };

    readonly string _path;
    readonly List<string> _lines = new();
    readonly Dictionary<string, Control> _controls = new();

    public ServerPropertiesForm(string workDir)
    {
        _path = Path.Combine(workDir, "server.properties");
        Text = "server.properties";
        Icon = Program.AppIcon;
        ClientSize = new Size(900, 780);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(700, 500);

        if (File.Exists(_path)) _lines.AddRange(File.ReadAllLines(_path, Encoding.UTF8));
        var values = new Dictionary<string, string>();
        foreach (var l in _lines)
        {
            if (l.TrimStart().StartsWith("#") || !l.Contains('=')) continue;
            int i = l.IndexOf('=');
            values[l.Substring(0, i).Trim()] = Unescape(l.Substring(i + 1));
        }

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10) };
        var g = new FormGrid();
        scroll.Controls.Add(g.Table);

        foreach (var p in Props)
        {
            string v = values.TryGetValue(p.Key, out var x) ? x : p.Default;
            Control c;
            switch (p.Kind)
            {
                case "bool":
                    c = new CheckBox { Checked = v.Equals("true", StringComparison.OrdinalIgnoreCase), AutoSize = true };
                    break;
                case "int":
                    var num = new NumericUpDown { Minimum = 0, Maximum = 100000 };
                    num.Value = int.TryParse(v, out var n) ? Math.Clamp(n, 0, 100000) : 0;
                    c = num;
                    break;
                case "choice":
                    var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                    cb.Items.AddRange(p.Choices.Cast<object>().ToArray());
                    cb.SelectedItem = v;
                    if (cb.SelectedIndex < 0 && cb.Items.Count > 0) cb.SelectedIndex = 0;
                    c = cb;
                    break;
                default:
                    c = new TextBox { Text = v };
                    break;
            }
            _controls[p.Key] = c;
            g.Row(p.Label, c);
        }

        string note = File.Exists(_path)
            ? "Los cambios se aplican al reiniciar el servidor."
            : "Todavia no existe server.properties: se creara con estos valores.";
        g.Full(new Label { Text = note, AutoSize = true, Tag = "muted" }, 16);

        var save = new Button { Text = "Guardar" };
        var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel };
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Bottom,
            AutoSize = true,
            Padding = new Padding(8)
        };
        row.Controls.Add(cancel);
        row.Controls.Add(save);
        save.Click += (_, _) => Save();

        Controls.Add(scroll);
        Controls.Add(row);
        CancelButton = cancel;
        Theme.Apply(this);
    }

    string ValueOf(Prop p)
    {
        var c = _controls[p.Key];
        return c switch
        {
            CheckBox cb => cb.Checked ? "true" : "false",
            NumericUpDown n => ((int)n.Value).ToString(),
            ComboBox co => co.SelectedItem as string ?? p.Default,
            _ => Escape(c.Text)
        };
    }

    void Save()
    {
        try
        {
            var done = new HashSet<string>();
            for (int i = 0; i < _lines.Count; i++)
            {
                var l = _lines[i];
                if (l.TrimStart().StartsWith("#") || !l.Contains('=')) continue;
                string key = l.Substring(0, l.IndexOf('=')).Trim();
                var prop = Props.FirstOrDefault(p => p.Key == key);
                if (prop == null) continue;
                _lines[i] = key + "=" + ValueOf(prop);
                done.Add(key);
            }
            foreach (var p in Props)
                if (!done.Contains(p.Key)) _lines.Add(p.Key + "=" + ValueOf(p));

            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            File.WriteAllLines(_path, _lines, new UTF8Encoding(false));
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "No se pudo guardar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // Java .properties admite \uXXXX: asi las tildes funcionan en cualquier version
    static string Escape(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s)
            sb.Append(c > 127 ? "\\u" + ((int)c).ToString("x4") : c.ToString());
        return sb.ToString();
    }

    static string Unescape(string s) =>
        Regex.Replace(s, @"\\u([0-9a-fA-F]{4})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());
}
