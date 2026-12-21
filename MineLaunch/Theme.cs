using System.Drawing.Text;

namespace MineLaunch;

/// <summary>Estilo Minecraft: fuente pixelada, colores piedra/tierra y botones planos.</summary>
public static class Theme
{
    public static readonly Color Bg = Color.FromArgb(38, 38, 38);
    public static readonly Color Panel = Color.FromArgb(56, 56, 56);
    public static readonly Color Field = Color.FromArgb(18, 18, 18);
    public static readonly Color Text = Color.FromArgb(235, 235, 235);
    public static readonly Color Muted = Color.FromArgb(170, 170, 170);
    public static readonly Color Stone = Color.FromArgb(112, 112, 112);
    public static readonly Color StoneHover = Color.FromArgb(122, 138, 196);
    public static readonly Color StoneDown = Color.FromArgb(80, 80, 80);
    public static readonly Color Green = Color.FromArgb(70, 130, 36);
    public static readonly Color GreenHover = Color.FromArgb(96, 168, 52);
    public static readonly Color Yellow = Color.FromArgb(255, 255, 85);

    static readonly PrivateFontCollection Pfc = new();
    static readonly FontFamily Family;
    static readonly int Unit;     // pixeles de pantalla por "pixel" de la fuente (2 normal, 3 en pantallas grandes)

    static Font _body, _big, _title;

    static Theme()
    {
        try
        {
            using var g = Graphics.FromHwnd(IntPtr.Zero);
            Unit = g.DpiX >= 144 ? 3 : 2;
        }
        catch { Unit = 2; }

        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Assets", "minecraft.ttf");
            if (File.Exists(path))
            {
                Pfc.AddFontFile(path);
                Family = Pfc.Families[0];
            }
        }
        catch { Family = null; }
    }

    public static bool HasFont => Family != null;

    static Font Make(int fontPixels)
    {
        if (Family != null)
            return new Font(Family, fontPixels * Unit, FontStyle.Regular, GraphicsUnit.Pixel);
        return new Font("Segoe UI", fontPixels * Unit * 0.5f, FontStyle.Regular, GraphicsUnit.Point);
    }

    /// <summary>Texto normal (8 px de fuente = 16 px en pantalla).</summary>
    public static Font Body => _body ??= Make(8);
    public static Font Big => _big ??= Make(12);
    public static Font Title => _title ??= Make(16);

    public static Image Logo(int size)
    {
        try
        {
            string p = Path.Combine(AppContext.BaseDirectory, "Assets", "icon.ico");
            if (File.Exists(p))
            {
                using var ico = new Icon(p, new Size(size, size));
                return ico.ToBitmap();
            }
        }
        catch { }
        return Program.AppIcon?.ToBitmap();
    }

    static Image _background;
    static bool _bgLoaded;

    /// <summary>Textura de fondo (tierra de Minecraft). Null si falta el archivo.</summary>
    public static Image Background
    {
        get
        {
            if (!_bgLoaded)
            {
                _bgLoaded = true;
                try
                {
                    string p = Path.Combine(AppContext.BaseDirectory, "Assets", "background.png");
                    if (File.Exists(p))
                    {
                        // se carga en memoria para no dejar el archivo bloqueado
                        using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read);
                        using var tmp = Image.FromStream(fs);
                        _background = new Bitmap(tmp);
                    }
                }
                catch { _background = null; }
            }
            return _background;
        }
    }

    public static void Apply(Control c)
    {
        string tag = c.Tag as string;

        switch (c)
        {
            case Form f:
                f.BackColor = Bg;
                f.ForeColor = Text;
                if (Background != null)
                {
                    f.BackgroundImage = Background;
                    f.BackgroundImageLayout = ImageLayout.Tile;
                }
                break;
            case Panel _:
            case GroupBox _:
                if (Background != null) c.BackColor = Color.Transparent;
                c.ForeColor = Text;
                break;
            case Button b:
                StyleButton(b, tag == "primary");
                break;
            case RichTextBox rtb:
                rtb.BackColor = Field;
                rtb.ForeColor = Text;
                rtb.BorderStyle = BorderStyle.FixedSingle;
                break;
            case TextBox t:
                t.BackColor = Field;
                t.ForeColor = Text;
                t.BorderStyle = BorderStyle.FixedSingle;
                break;
            case ComboBox cb:
                cb.FlatStyle = FlatStyle.Flat;
                cb.BackColor = Field;
                cb.ForeColor = Text;
                break;
            case NumericUpDown n:
                n.BackColor = Field;
                n.ForeColor = Text;
                n.BorderStyle = BorderStyle.FixedSingle;
                break;
            case ListBox lb:
                lb.BackColor = Field;
                lb.ForeColor = Text;
                lb.BorderStyle = BorderStyle.FixedSingle;
                break;
            case ListView lv:
                lv.BackColor = Field;
                lv.ForeColor = Text;
                lv.BorderStyle = BorderStyle.FixedSingle;
                break;
            case ProgressBar:
                break;
            default:
                c.ForeColor = c is Label lbl && tag == "muted" ? Muted : Text;
                if (Background != null && c is Label or CheckBox or RadioButton) c.BackColor = Color.Transparent;
                break;
        }

        c.Font = tag switch
        {
            "title" => Title,
            "big" or "primary" => Big,
            _ => Body
        };

        foreach (Control child in c.Controls) Apply(child);
    }

    public static void ApplyMenu(ContextMenuStrip m)
    {
        m.Font = Body;
        m.BackColor = Panel;
        m.ForeColor = Text;
    }

    static void StyleButton(Button b, bool primary)
    {
        b.UseVisualStyleBackColor = false;
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderColor = Color.Black;
        b.FlatAppearance.BorderSize = 2;
        b.BackColor = primary ? Green : Stone;
        b.ForeColor = Color.White;
        b.FlatAppearance.MouseOverBackColor = primary ? GreenHover : StoneHover;
        b.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(50, 100, 25) : StoneDown;
        b.AutoSize = true;
        b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        b.Padding = new Padding(10, 2, 10, 4);
        b.MinimumSize = new Size(0, 8 * Unit * 2 + 12);
        b.Margin = new Padding(4);
        b.TextAlign = ContentAlignment.MiddleCenter;
    }
}

/// <summary>Etiqueta con sombra de texto como los titulos de Minecraft.</summary>
public class ShadowLabel : Label
{
    public Color ShadowColor { get; set; } = Color.FromArgb(63, 63, 21);

    protected override void OnPaint(PaintEventArgs e)
    {
        int off = Math.Max(2, Font.Height / 12);
        var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        var r = ClientRectangle;
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(r.X + off, r.Y + off, r.Width, r.Height), ShadowColor, flags);
        TextRenderer.DrawText(e.Graphics, Text, Font, r, ForeColor, flags);
    }
}
