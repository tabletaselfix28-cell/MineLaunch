using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace MineLaunch;

/// <summary>
/// Iconos de perfil: bloques en pixel art dibujados por codigo (16x16) o una imagen propia del usuario.
/// Profile.IconKey: "" = por defecto (hierba), "builtin:xxx" o "file:nombre.png" (carpeta icons de la app).
/// </summary>
public static class ProfileIcons
{
    public static readonly (string Key, string Label)[] BuiltIn =
    {
        ("grass", "Hierba"), ("dirt", "Tierra"), ("stone", "Piedra"), ("cobble", "Adoquín"),
        ("planks", "Madera"), ("diamond", "Diamante"), ("gold", "Oro"), ("tnt", "Explosivo"),
        ("obsidian", "Obsidiana"), ("sand", "Arena"), ("netherrack", "Nether"), ("lava", "Lava")
    };

    public static string IconsDir => Path.Combine(Config.AppDir, "icons");

    static readonly Dictionary<string, Bitmap> Cache = new();

    public static Bitmap Get(Profile p, int size) => Get(p?.IconKey, size);

    public static Bitmap Get(string key, int size)
    {
        if (string.IsNullOrEmpty(key)) key = "builtin:grass";
        string ck = key + "@" + size;
        if (Cache.TryGetValue(ck, out var hit)) return hit;

        Bitmap src = null;
        if (key.StartsWith("file:"))
        {
            try
            {
                string path = Path.Combine(IconsDir, Path.GetFileName(key.Substring(5)));
                if (File.Exists(path))
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    using var img = Image.FromStream(fs);
                    src = new Bitmap(img);
                }
            }
            catch { }
        }
        src ??= Draw(key.StartsWith("builtin:") ? key.Substring(8) : "grass");

        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.InterpolationMode = key.StartsWith("file:") ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(src, new Rectangle(0, 0, size, size));
        }
        src.Dispose();
        Cache[ck] = bmp;
        return bmp;
    }

    /// <summary>Copia una imagen del usuario a la carpeta de iconos (64x64 PNG) y devuelve la clave.</summary>
    public static string ImportCustom(string profileId, string path)
    {
        Directory.CreateDirectory(IconsDir);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var img = Image.FromStream(fs);

        // recorte cuadrado centrado
        int side = Math.Min(img.Width, img.Height);
        var srcRect = new Rectangle((img.Width - side) / 2, (img.Height - side) / 2, side, side);
        using var bmp = new Bitmap(64, 64, PixelFormat.Format32bppArgb);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, new Rectangle(0, 0, 64, 64), srcRect, GraphicsUnit.Pixel);
        }

        string name = $"{profileId}-{DateTime.Now:yyyyMMddHHmmss}.png";
        bmp.Save(Path.Combine(IconsDir, name), ImageFormat.Png);
        return "file:" + name;
    }

    // ---------- pixel art ----------

    static Bitmap Draw(string kind)
    {
        var b = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
        int seed = 17;
        foreach (char ch in kind) seed = seed * 31 + ch;
        var rnd = new Random(seed);

        Color Noise(Color c, int amt)
        {
            int d = rnd.Next(-amt, amt + 1);
            return Color.FromArgb(255, Clamp(c.R + d), Clamp(c.G + d), Clamp(c.B + d));
        }

        void Fill(Color c, int amt)
        {
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++) b.SetPixel(x, y, Noise(c, amt));
        }

        void Blob(int x0, int y0, Color c)
        {
            for (int y = 0; y < 2; y++)
                for (int x = 0; x < 2; x++)
                    if (x0 + x < 16 && y0 + y < 16) b.SetPixel(x0 + x, y0 + y, Noise(c, 14));
        }

        var dirt = Color.FromArgb(134, 96, 67);
        var stone = Color.FromArgb(125, 125, 125);

        switch (kind)
        {
            case "dirt": Fill(dirt, 16); break;
            case "stone": Fill(stone, 14); break;
            case "sand": Fill(Color.FromArgb(219, 207, 163), 10); break;
            case "netherrack":
                Fill(Color.FromArgb(111, 54, 53), 14);
                for (int i = 0; i < 14; i++) b.SetPixel(rnd.Next(16), rnd.Next(16), Color.FromArgb(78, 30, 32));
                break;
            case "obsidian":
                Fill(Color.FromArgb(20, 18, 29), 8);
                for (int i = 0; i < 18; i++) b.SetPixel(rnd.Next(16), rnd.Next(16), Color.FromArgb(52, 36, 86));
                break;
            case "lava":
                Fill(Color.FromArgb(224, 96, 16), 20);
                for (int i = 0; i < 26; i++) b.SetPixel(rnd.Next(16), rnd.Next(16), Color.FromArgb(255, 200, 60));
                break;
            case "cobble":
                Fill(Color.FromArgb(118, 118, 118), 12);
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++)
                        if (y % 5 == 0 || (x + (y / 5 % 2) * 4) % 8 == 0)
                            b.SetPixel(x, y, Noise(Color.FromArgb(70, 70, 70), 6));
                break;
            case "planks":
                Fill(Color.FromArgb(171, 136, 80), 8);
                for (int y = 3; y < 16; y += 4)
                    for (int x = 0; x < 16; x++) b.SetPixel(x, y, Color.FromArgb(120, 92, 52));
                for (int y = 0; y < 16; y++)
                {
                    int jx = ((y / 4) % 2 == 0) ? 5 : 11;
                    if (y % 4 != 3) b.SetPixel(jx, y, Color.FromArgb(138, 106, 60));
                }
                break;
            case "diamond":
                Fill(stone, 14);
                Blob(3, 3, Color.FromArgb(92, 219, 213)); Blob(9, 2, Color.FromArgb(92, 219, 213));
                Blob(5, 9, Color.FromArgb(92, 219, 213)); Blob(11, 10, Color.FromArgb(92, 219, 213));
                Blob(2, 12, Color.FromArgb(92, 219, 213));
                break;
            case "gold":
                Fill(stone, 14);
                Blob(3, 3, Color.FromArgb(252, 238, 75)); Blob(10, 3, Color.FromArgb(252, 238, 75));
                Blob(6, 8, Color.FromArgb(252, 238, 75)); Blob(11, 11, Color.FromArgb(252, 238, 75));
                Blob(2, 11, Color.FromArgb(252, 238, 75));
                break;
            case "tnt":
                Fill(Color.FromArgb(200, 54, 40), 10);
                for (int y = 5; y < 11; y++)
                    for (int x = 0; x < 16; x++) b.SetPixel(x, y, Noise(Color.FromArgb(225, 225, 215), 6));
                for (int x = 3; x < 13; x += 3)
                    for (int y = 6; y < 10; y++) b.SetPixel(x, y, Color.FromArgb(60, 60, 60));
                break;
            default: // grass
                Fill(dirt, 16);
                for (int x = 0; x < 16; x++)
                {
                    int depth = 3 + rnd.Next(0, 3);
                    for (int y = 0; y < depth; y++)
                        b.SetPixel(x, y, Noise(Color.FromArgb(96, 158, 56), 16));
                }
                break;
        }

        // borde oscuro de 1 px para que se vea como "bloque"
        for (int i = 0; i < 16; i++)
        {
            Darken(b, i, 0); Darken(b, i, 15); Darken(b, 0, i); Darken(b, 15, i);
        }
        return b;
    }

    static void Darken(Bitmap b, int x, int y)
    {
        var c = b.GetPixel(x, y);
        b.SetPixel(x, y, Color.FromArgb(255, c.R * 3 / 5, c.G * 3 / 5, c.B * 3 / 5));
    }

    static int Clamp(int v) => v < 0 ? 0 : v > 255 ? 255 : v;
}

/// <summary>Ventana para elegir el icono de un perfil.</summary>
public class IconPickerForm : Form
{
    public string ResultKey { get; private set; }
    readonly string _profileId;
    readonly FlowLayoutPanel _flow = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10) };
    readonly List<PictureBox> _boxes = new();
    string _selected;

    public IconPickerForm(string profileId, string current)
    {
        _profileId = profileId;
        _selected = current ?? "";
        ResultKey = _selected;

        Text = "Elegir icono";
        Icon = Program.AppIcon;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(760, 520);
        MinimumSize = new Size(560, 400);

        foreach (var (key, label) in ProfileIcons.BuiltIn) AddBox("builtin:" + key, label);
        if (_selected.StartsWith("file:")) AddBox(_selected, "Mi imagen");

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(8), FlowDirection = FlowDirection.RightToLeft };
        var ok = new Button { Text = "Aceptar", Width = 110, Height = 34 };
        var cancel = new Button { Text = "Cancelar", Width = 110, Height = 34, DialogResult = DialogResult.Cancel };
        var custom = new Button { Text = "Usar una imagen mía...", Width = 250, Height = 34 };
        ok.Click += (_, _) => { ResultKey = _selected; DialogResult = DialogResult.OK; Close(); };
        custom.Click += (_, _) => PickFile();
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(custom);

        Controls.Add(_flow);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;

        Theme.Apply(this);
        Highlight();
    }

    void AddBox(string key, string label)
    {
        var pb = new PictureBox
        {
            Width = 112, Height = 112, Tag = key, Cursor = Cursors.Hand,
            SizeMode = PictureBoxSizeMode.CenterImage, Margin = new Padding(8),
            Image = ProfileIcons.Get(key, 80)
        };
        pb.Click += (_, _) => { _selected = key; Highlight(); };
        pb.DoubleClick += (_, _) => { _selected = key; ResultKey = key; DialogResult = DialogResult.OK; Close(); };
        new ToolTip().SetToolTip(pb, label);
        _boxes.Add(pb);
        _flow.Controls.Add(pb);
    }

    void Highlight()
    {
        string cur = string.IsNullOrEmpty(_selected) ? "builtin:grass" : _selected;
        foreach (var pb in _boxes)
            pb.BackColor = (string)pb.Tag == cur ? Theme.Green : Color.FromArgb(70, 0, 0, 0);
    }

    void PickFile()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Elige una imagen para el icono",
            Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico|Todos|*.*"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            string key = ProfileIcons.ImportCustom(_profileId, dlg.FileName);
            _selected = key;
            AddBox(key, "Mi imagen");
            Highlight();
        }
        catch (Exception ex) { MessageBox.Show(this, "No se pudo usar esa imagen: " + ex.Message, "MineLaunch"); }
    }
}
