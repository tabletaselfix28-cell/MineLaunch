using System.Diagnostics;
using System.Text.Json;

namespace MineLaunch;

public class MainForm : Form
{
    readonly Settings _s = Config.Load();

    readonly ListBox _lst = new() { Dock = DockStyle.Fill, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed };
    readonly Label _info = new() { Dock = DockStyle.Fill, AutoSize = false };
    readonly Button _play = new() { Text = "JUGAR", Tag = "primary" };
    readonly Button _stop = new() { Text = "Detener", Enabled = false };
    readonly Button _modsBtn = new() { Text = "Mods y recursos..." };
    readonly Button _mapBtn = new() { Text = "Importar mapa..." };
    readonly Button _serverBtn = new() { Text = "Servidores..." };
    readonly Button _versionsBtn = new() { Text = "Versiones..." };
    readonly Button _openDir = new() { Text = "Abrir carpeta del juego" };
    readonly Button _rootBtn = new() { Text = "Carpeta de datos..." };
    readonly ContextMenuStrip _mapMenu = new();
    readonly ContextMenuStrip _versionsMenu = new();
    readonly ProgressBar _pb = new() { Dock = DockStyle.Fill, Minimum = 0, Maximum = 100 };
    readonly Label _status = new() { AutoSize = true, Text = "Listo." };
    readonly TextBox _log = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = false
    };

    readonly Button _new = new() { Text = "Nuevo" };
    readonly Button _edit = new() { Text = "Editar" };
    readonly Button _dup = new() { Text = "Duplicar" };
    readonly Button _del = new() { Text = "Eliminar" };

    Process _proc;
    CancellationTokenSource _cts;
    ServerForm _serverForm;
    bool _busy;

    public MainForm()
    {
        Text = "MineLaunch";
        Icon = Program.AppIcon;
        ClientSize = new Size(1560, 940);
        MinimumSize = new Size(1200, 720);
        StartPosition = FormStartPosition.CenterScreen;

        // ----- cabecera con el logo -----
        var header = new Panel { Dock = DockStyle.Top, Height = 84, Padding = new Padding(12, 8, 12, 8) };
        var logo = new PictureBox
        {
            Image = Theme.Logo(64),
            SizeMode = PictureBoxSizeMode.Zoom,
            Width = 68,
            Dock = DockStyle.Left
        };
        var title = new ShadowLabel
        {
            Text = "MineLaunch",
            Tag = "title",
            AutoSize = false,
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 0, 0, 0)
        };
        header.Controls.Add(title);
        header.Controls.Add(logo);

        // ----- panel izquierdo: perfiles -----
        var left = new Panel { Dock = DockStyle.Left, Width = 360, Padding = new Padding(10) };
        var leftBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        leftBtns.Controls.AddRange(new Control[] { _new, _edit, _dup, _del });
        var leftTitle = new Label { Text = "Perfiles", Dock = DockStyle.Top, Height = 40, Tag = "big" };
        left.Controls.Add(_lst);
        left.Controls.Add(leftBtns);
        left.Controls.Add(leftTitle);

        // ----- panel derecho -----
        var right = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(10)
        };
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 190));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var rightBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        rightBtns.Controls.AddRange(new Control[]
        {
            _play, _stop, _modsBtn, _mapBtn, _serverBtn, _versionsBtn, _openDir, _rootBtn
        });

        right.Controls.Add(_info, 0, 0);
        right.Controls.Add(rightBtns, 0, 1);
        right.Controls.Add(_pb, 0, 2);
        right.Controls.Add(_status, 0, 3);
        right.Controls.Add(_log, 0, 4);

        Controls.Add(right);
        Controls.Add(left);
        Controls.Add(header);

        // ----- menus -----
        _mapMenu.Items.Add("Desde un .zip...", null, (_, _) => _ = ImportMapAsync("zip"));
        _mapMenu.Items.Add("Desde una carpeta...", null, (_, _) => _ = ImportMapAsync("folder"));
        _mapMenu.Items.Add("Desde una URL (enlace directo a .zip)...", null, (_, _) => _ = ImportMapAsync("url"));
        _versionsMenu.Items.Add("Catálogo de versiones (descargar .json y .jar)...", null, (_, _) => OpenCatalog());
        _versionsMenu.Items.Add("Crear versión desde un .jar (Alpha/Beta)...", null, (_, _) => OpenLegacy());

        // ----- eventos -----
        _lst.ItemHeight = Math.Max(72, Theme.Body.Height * 2 + 20);
        _lst.DrawItem += DrawProfile;
        _lst.SelectedIndexChanged += (_, _) => { UpdateInfo(); SaveLast(); };
        _lst.DoubleClick += (_, _) => EditProfile();
        _new.Click += (_, _) => NewProfile();
        _edit.Click += (_, _) => EditProfile();
        _dup.Click += (_, _) => DuplicateProfile();
        _del.Click += (_, _) => DeleteProfile();
        _play.Click += async (_, _) => await PlayAsync();
        _stop.Click += (_, _) => StopGame();
        _openDir.Click += (_, _) => OpenGameDir();
        _rootBtn.Click += (_, _) => ChooseRoot();
        _modsBtn.Click += (_, _) => OpenModBrowser();
        _serverBtn.Click += (_, _) => OpenServers();
        _mapBtn.Click += (_, _) => _mapMenu.Show(_mapBtn, new Point(0, _mapBtn.Height));
        _versionsBtn.Click += (_, _) => _versionsMenu.Show(_versionsBtn, new Point(0, _versionsBtn.Height));

        Theme.Apply(this);
        Theme.ApplyMenu(_mapMenu);
        Theme.ApplyMenu(_versionsMenu);
        title.ForeColor = Theme.Yellow;

        RefreshList(_s.LastProfileId);
        Log("Elige o crea un perfil y pulsa JUGAR. La carpeta de guardado se define en cada perfil.");
    }

    // ----------------- Perfiles -----------------

    void DrawProfile(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var p = (Profile)_lst.Items[e.Index];
        bool sel = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(sel ? Theme.Stone : Theme.Field))
            e.Graphics.FillRectangle(bg, e.Bounds);

        int pad = 8;
        int sz = e.Bounds.Height - pad * 2;
        e.Graphics.DrawImage(ProfileIcons.Get(p, sz), e.Bounds.X + pad, e.Bounds.Y + pad, sz, sz);

        int tx = e.Bounds.X + pad * 2 + sz;
        int tw = Math.Max(10, e.Bounds.Right - tx - pad);
        var flags = TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        string sub = p.UseCustomJar ? Path.GetFileName(p.JarPath ?? "") : p.VersionId;
        int h = Theme.Body.Height;
        int y0 = e.Bounds.Y + (e.Bounds.Height - h * 2 - 4) / 2;
        TextRenderer.DrawText(e.Graphics, p.Name ?? "", Theme.Body, new Rectangle(tx, y0, tw, h), Theme.Text, flags);
        TextRenderer.DrawText(e.Graphics, string.IsNullOrEmpty(sub) ? "(sin versión)" : sub, Theme.Body,
            new Rectangle(tx, y0 + h + 4, tw, h), sel ? Theme.Text : Theme.Muted, flags);
    }

    Profile Selected => _lst.SelectedItem as Profile;

    void RefreshList(string selectId = null)
    {
        _lst.Items.Clear();
        foreach (var p in _s.Profiles) _lst.Items.Add(p);
        if (_lst.Items.Count > 0)
        {
            var sel = _s.Profiles.FirstOrDefault(p => p.Id == selectId) ?? _s.Profiles[0];
            _lst.SelectedItem = sel;
        }
        UpdateInfo();
    }

    void UpdateInfo()
    {
        var p = Selected;
        bool has = p != null;
        _edit.Enabled = _dup.Enabled = _del.Enabled = has && !_busy;
        _play.Enabled = has && !_busy;
        _openDir.Enabled = has;

        if (!has)
        {
            _info.Text = "No hay perfiles todavía.\r\nPulsa \"Nuevo\" para crear el primero.";
            return;
        }
        string src = p.UseCustomJar ? $".jar propio: {p.JarPath}" : $"Minecraft {p.VersionId}";
        _info.Text =
            $"{p.Name}\r\n\r\n" +
            $"Usuario: {p.Username}\r\n" +
            $"Origen: {src}\r\n" +
            $"Guardados en: {p.GameDir}\r\n" +
            $"Java: {(string.IsNullOrWhiteSpace(p.JavaPath) ? "automático" : p.JavaPath)}   RAM: {p.RamMb} MB";
    }

    void SaveLast()
    {
        if (Selected != null) { _s.LastProfileId = Selected.Id; Config.Save(_s); }
    }

    void AddProfile(Profile np)
    {
        _s.Profiles.Add(np);
        Config.Save(_s);
        RefreshList(np.Id);
    }

    void NewProfile()
    {
        var p = new Profile
        {
            Name = "Perfil " + (_s.Profiles.Count + 1),
            RamMb = 2048
        };
        p.GameDir = Path.Combine(_s.RootDir, "instances", p.Name);
        using var f = new ProfileForm(p, _s);
        if (f.ShowDialog(this) == DialogResult.OK) AddProfile(p);
    }

    void EditProfile()
    {
        var p = Selected;
        if (p == null || _busy) return;
        using var f = new ProfileForm(p, _s);
        if (f.ShowDialog(this) == DialogResult.OK)
        {
            Config.Save(_s);
            RefreshList(p.Id);
        }
    }

    void DuplicateProfile()
    {
        var p = Selected;
        if (p == null) return;
        var copy = JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(p));
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Name = p.Name + " (copia)";
        AddProfile(copy);
    }

    void DeleteProfile()
    {
        var p = Selected;
        if (p == null) return;
        var r = MessageBox.Show(this,
            $"¿Eliminar el perfil \"{p.Name}\"?\n\nLa carpeta del juego y tus mundos NO se borran.",
            "Eliminar perfil", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (r != DialogResult.Yes) return;
        _s.Profiles.Remove(p);
        Config.Save(_s);
        RefreshList();
    }

    void OpenGameDir()
    {
        var p = Selected;
        if (p == null || string.IsNullOrWhiteSpace(p.GameDir)) return;
        try
        {
            Directory.CreateDirectory(p.GameDir);
            Process.Start(new ProcessStartInfo(p.GameDir) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }

    void ChooseRoot()
    {
        using var d = new FolderBrowserDialog
        {
            Description = "Carpeta para versiones, librerías y recursos descargados (se comparte entre perfiles).\n" +
                          "Los archivos ya descargados NO se mueven solos.",
            SelectedPath = _s.RootDir
        };
        if (d.ShowDialog(this) == DialogResult.OK)
        {
            _s.RootDir = d.SelectedPath;
            Config.Save(_s);
            Log("Carpeta de datos: " + _s.RootDir);
        }
    }

    // ----------------- Herramientas -----------------

    void OpenModBrowser()
    {
        var p = Selected;
        if (p == null) { MessageBox.Show(this, "Selecciona o crea un perfil primero."); return; }
        if (string.IsNullOrWhiteSpace(p.GameDir)) { MessageBox.Show(this, "Este perfil no tiene carpeta de juego."); return; }
        using var f = new ModBrowserForm(p, _s, AddProfile);
        f.ShowDialog(this);
    }

    void OpenServers()
    {
        if (_serverForm == null || _serverForm.IsDisposed)
        {
            _serverForm = new ServerForm(_s);
            _serverForm.Show(this);
        }
        else
        {
            _serverForm.WindowState = FormWindowState.Normal;
            _serverForm.Activate();
        }
    }

    void OpenCatalog()
    {
        using var f = new VersionCatalogForm(_s);
        f.ShowDialog(this);
    }

    void OpenLegacy()
    {
        using var f = new LegacyVersionForm(_s, AddProfile);
        f.ShowDialog(this);
    }

    async Task ImportMapAsync(string mode)
    {
        var p = Selected;
        if (p == null || string.IsNullOrWhiteSpace(p.GameDir))
        {
            MessageBox.Show(this, "Selecciona un perfil con carpeta de juego primero.");
            return;
        }
        try
        {
            string dest;
            if (mode == "zip")
            {
                using var d = new OpenFileDialog { Filter = "Mapa de Minecraft (.zip)|*.zip" };
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string path = d.FileName;
                dest = await Task.Run(() => WorldImporter.ImportZip(path, p.GameDir));
            }
            else if (mode == "folder")
            {
                using var d = new FolderBrowserDialog { Description = "Elige la carpeta del mundo (la que contiene level.dat)" };
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string path = d.SelectedPath;
                dest = await Task.Run(() => WorldImporter.ImportFolder(path, p.GameDir));
            }
            else
            {
                string url = Dialogs.Input(this, "Importar mapa desde URL", "Enlace DIRECTO al .zip del mapa:");
                if (string.IsNullOrWhiteSpace(url)) return;
                Log("Descargando mapa...");
                string tmp = Path.Combine(Path.GetTempPath(), "minelaunch_map_" + Guid.NewGuid().ToString("N") + ".zip");
                try
                {
                    await MojangApi.DownloadAsync(url, tmp, null, CancellationToken.None);
                    dest = await Task.Run(() => WorldImporter.ImportZip(tmp, p.GameDir));
                }
                finally { try { File.Delete(tmp); } catch { } }
            }
            Log("Mapa importado en: " + dest);
            MessageBox.Show(this, "Mapa importado en la carpeta de guardado del perfil:\n" + dest, "MineLaunch");
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
            MessageBox.Show(this, ex.Message, "No se pudo importar el mapa", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ----------------- Jugar -----------------

    async Task PlayAsync()
    {
        var p = Selected;
        if (p == null || _busy) return;

        SetBusy(true);
        _cts = new CancellationTokenSource();
        Log($"---- {p.Name} ----");
        try
        {
            var psi = await GameLauncher.PrepareAsync(p, _s, Log, SetProgress, _cts.Token);

            Log("Iniciando Minecraft...");
            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (_, e) => { if (e.Data != null) Log(e.Data); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data != null) Log(e.Data); };
            proc.Exited += (_, _) =>
            {
                int code = 0;
                try { code = proc.ExitCode; } catch { }
                try
                {
                    BeginInvoke(() =>
                    {
                        Log($"Minecraft se cerró (código {code}).");
                        SetProgress(0, "Listo.");
                        SetBusy(false);
                    });
                }
                catch { }
            };
            _proc = proc;
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            SetProgress(100, "Minecraft en ejecución...");
        }
        catch (OperationCanceledException)
        {
            Log("Cancelado.");
            SetProgress(0, "Cancelado.");
            SetBusy(false);
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
            SetProgress(0, "Error.");
            SetBusy(false);
            MessageBox.Show(this, ex.Message, "No se pudo iniciar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void StopGame()
    {
        try
        {
            if (_proc != null && !_proc.HasExited) _proc.Kill(true);
            else _cts?.Cancel();
        }
        catch { }
    }

    void SetBusy(bool busy)
    {
        _busy = busy;
        _play.Enabled = !busy && Selected != null;
        _stop.Enabled = busy;
        _lst.Enabled = !busy;
        _new.Enabled = !busy;
        _rootBtn.Enabled = !busy;
        _modsBtn.Enabled = !busy;
        _edit.Enabled = _dup.Enabled = _del.Enabled = !busy && Selected != null;
    }

    void SetProgress(int pct, string text)
    {
        if (InvokeRequired) { BeginInvoke(() => SetProgress(pct, text)); return; }
        _pb.Value = Math.Clamp(pct, 0, 100);
        _status.Text = text;
    }

    void Log(string line)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(line)); return; }
        _log.AppendText(line + "\r\n");
    }
}
