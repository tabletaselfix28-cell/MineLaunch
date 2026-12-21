namespace MineLaunch;

/// <summary>Editor de perfil: versión/jar, carpeta de guardado, Java, RAM...</summary>
public class ProfileForm : Form
{
    readonly Profile _p;
    readonly Settings _s;

    readonly TextBox txtName = new();
    readonly TextBox txtUser = new();
    readonly PictureBox picIcon = new() { Width = 72, Height = 72, SizeMode = PictureBoxSizeMode.CenterImage };
    string _iconKey = "";
    readonly TextBox txtJar = new();
    readonly TextBox txtLibs = new();
    readonly TextBox txtNatives = new();
    readonly TextBox txtMain = new();
    readonly TextBox txtGame = new();
    readonly TextBox txtJava = new();
    readonly TextBox txtJvm = new();
    readonly RadioButton rdoMojang = new() { Text = "Versión oficial de Mojang (se descarga sola)", AutoSize = true };
    readonly RadioButton rdoJar = new() { Text = "Mi propio .jar (con .json al lado = versión completa; sin .json = jar suelto)", AutoSize = true };
    readonly ComboBox cmbVersion = new() { DropDownStyle = ComboBoxStyle.DropDown };
    readonly CheckBox chkSnap = new() { Text = "Snapshots", AutoSize = true };
    readonly NumericUpDown numRam = new() { Minimum = 512, Maximum = 65536, Increment = 256 };

    readonly List<Control> _jarControls = new();
    readonly List<Control> _mojangControls = new();
    TableLayoutPanel _grid;
    int _row;
    List<(string Id, string Type)> _all;

    public Profile Result => _p;

    public ProfileForm(Profile p, Settings s)
    {
        _p = p;
        _s = s;

        Text = "Perfil";
        Icon = Program.AppIcon;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1220, 900);
        MinimumSize = new Size(960, 640);

        BuildUi();
        LoadFromProfile();
        Theme.Apply(this);

        Shown += async (_, _) => await LoadVersionsAsync();
    }

    void BuildUi()
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10) };
        _grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 3
        };
        _grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        scroll.Controls.Add(_grid);

        Row("Nombre del perfil", txtName);
        Row("Usuario (offline)", txtUser);

        var iconPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var btnIcon = new Button { Text = "Elegir icono...", AutoSize = true };
        btnIcon.Click += (_, _) =>
        {
            using var f = new IconPickerForm(_p.Id, _iconKey);
            if (f.ShowDialog(this) == DialogResult.OK) { _iconKey = f.ResultKey; ShowIcon(); }
        };
        iconPanel.Controls.Add(picIcon);
        iconPanel.Controls.Add(btnIcon);
        Row("Icono", iconPanel);

        Full(rdoMojang);
        var verButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var btnFabric = new Button { Text = "Instalar Fabric", AutoSize = true };
        var btnQuilt = new Button { Text = "Instalar Quilt", AutoSize = true };
        btnFabric.Click += async (_, _) => await InstallLoaderAsync("fabric");
        btnQuilt.Click += async (_, _) => await InstallLoaderAsync("quilt");
        var btnForge = new Button { Text = "Instalar Forge", AutoSize = true };
        var btnNeo = new Button { Text = "Instalar NeoForge", AutoSize = true };
        btnForge.Click += async (_, _) => await InstallForgeAsync("forge");
        btnNeo.Click += async (_, _) => await InstallForgeAsync("neoforge");
        verButtons.Controls.AddRange(new Control[] { btnFabric, btnQuilt, btnForge, btnNeo });
        Row("   Versión", cmbVersion, chkSnap, _mojangControls);
        Row("   Cargador de mods", verButtons, null, _mojangControls);

        Full(rdoJar);
        Row("   Archivo .jar", txtJar, BrowseBtn(txtJar, false, "JAR de Minecraft|*.jar|Todos|*.*"), _jarControls);
        Row("   Librerías extra (opc.)", txtLibs, BrowseBtn(txtLibs, true), _jarControls);
        Row("   Nativas .dll (opc.)", txtNatives, BrowseBtn(txtNatives, true), _jarControls);
        Row("   Clase principal (opc.)", txtMain, null, _jarControls);
        txtMain.PlaceholderText = "vacío = se lee del MANIFEST del jar";

        var gameLbl = new Label
        {
            Text = "Carpeta de guardado (mundos, mods, config, capturas...)",
            AutoSize = true,
            Tag = "big",
            Margin = new Padding(3, 14, 3, 0)
        };
        Full(gameLbl);
        Row("Carpeta del juego", txtGame, BrowseBtn(txtGame, true));

        Row("Java (java.exe)", txtJava, BrowseBtn(txtJava, false, "java.exe|java.exe;javaw.exe|Todos|*.*"));
        txtJava.PlaceholderText = "vacío = automático (busca el Java adecuado)";
        Row("RAM máxima (MB)", numRam);
        Row("Argumentos JVM extra", txtJvm);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 48,
            Padding = new Padding(8)
        };
        var ok = new Button { Text = "Guardar", Width = 100, Height = 30, DialogResult = DialogResult.None };
        var cancel = new Button { Text = "Cancelar", Width = 100, Height = 30, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => Save();
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);

        Controls.Add(scroll);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;

        rdoMojang.CheckedChanged += (_, _) => UpdateMode();
        rdoJar.CheckedChanged += (_, _) => UpdateMode();
        chkSnap.CheckedChanged += (_, _) => FillVersions();
    }

    void ShowIcon() => picIcon.Image = ProfileIcons.Get(_iconKey, 64);

    void Row(string label, Control c, Control extra = null, List<Control> group = null)
    {
        _grid.RowCount = _row + 1;
        _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 8, 3) };
        _grid.Controls.Add(lbl, 0, _row);
        c.Dock = DockStyle.Fill;
        _grid.Controls.Add(c, 1, _row);
        if (extra != null)
        {
            extra.Anchor = AnchorStyles.Left;
            _grid.Controls.Add(extra, 2, _row);
        }

        if (group != null)
        {
            group.Add(lbl);
            group.Add(c);
            if (extra != null) group.Add(extra);
        }
        _row++;
    }

    void Full(Control c)
    {
        _grid.RowCount = _row + 1;
        _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        c.Margin = new Padding(3, 12, 3, 3);
        _grid.Controls.Add(c, 0, _row);
        _grid.SetColumnSpan(c, 3);
        _row++;
    }

    Button BrowseBtn(TextBox t, bool folder, string filter = null)
    {
        var b = new Button { Text = "...", Width = 34, Height = 26 };
        b.Click += (_, _) =>
        {
            if (folder)
            {
                using var d = new FolderBrowserDialog { Description = "Elige una carpeta" };
                if (Directory.Exists(t.Text)) d.SelectedPath = t.Text;
                if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.SelectedPath;
            }
            else
            {
                using var d = new OpenFileDialog { Filter = filter ?? "Todos|*.*" };
                if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.FileName;
            }
        };
        return b;
    }

    void LoadFromProfile()
    {
        txtName.Text = _p.Name;
        txtUser.Text = _p.Username;
        _iconKey = _p.IconKey ?? "";
        ShowIcon();
        rdoJar.Checked = _p.UseCustomJar;
        rdoMojang.Checked = !_p.UseCustomJar;
        cmbVersion.Text = _p.VersionId;
        txtJar.Text = _p.JarPath;
        txtLibs.Text = _p.LibsDir;
        txtNatives.Text = _p.NativesDir;
        txtMain.Text = _p.MainClass;
        txtGame.Text = _p.GameDir;
        txtJava.Text = _p.JavaPath;
        numRam.Value = Math.Clamp(_p.RamMb, (int)numRam.Minimum, (int)numRam.Maximum);
        txtJvm.Text = _p.JvmArgs;
        UpdateMode();
    }

    void UpdateMode()
    {
        bool jar = rdoJar.Checked;
        foreach (var c in _jarControls) c.Enabled = jar;
        foreach (var c in _mojangControls) c.Enabled = !jar;
    }

    async Task InstallForgeAsync(string kind)
    {
        string name = kind == "forge" ? "Forge" : "NeoForge";
        string mc = LoaderInstaller.McVersionOf(cmbVersion.Text);
        if (string.IsNullOrWhiteSpace(mc))
        {
            MessageBox.Show(this, "Primero elige la versión de Minecraft (por ejemplo 1.20.1).", "MineLaunch");
            return;
        }

        List<(string Maven, string Label)> list;
        Enabled = false;
        UseWaitCursor = true;
        try { list = await LoaderInstaller.ListForgeAsync(kind, mc, CancellationToken.None); }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "No se pudo consultar " + name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        finally
        {
            Enabled = true;
            UseWaitCursor = false;
        }

        if (list.Count == 0)
        {
            MessageBox.Show(this, $"{name} no tiene versiones para Minecraft {mc}.", "MineLaunch");
            return;
        }

        string pick = Dialogs.Pick(this, $"Versión de {name} para Minecraft {mc}", list.Select(x => x.Label).ToList());
        if (pick == null) return;
        string maven = list.First(x => x.Label == pick).Maven;

        using var f = new LoaderInstallForm(_s.RootDir, kind, mc, maven);
        if (f.ShowDialog(this) == DialogResult.OK && f.ResultId != null)
        {
            if (!cmbVersion.Items.Contains(f.ResultId)) cmbVersion.Items.Add(f.ResultId);
            cmbVersion.Text = f.ResultId;
        }
    }

    async Task InstallLoaderAsync(string loader)
    {
        string mc = LoaderInstaller.McVersionOf(cmbVersion.Text);
        if (string.IsNullOrWhiteSpace(mc))
        {
            MessageBox.Show(this, "Primero elige la versión de Minecraft (por ejemplo 1.20.1).", "MineLaunch");
            return;
        }
        Enabled = false;
        UseWaitCursor = true;
        try
        {
            string id = await LoaderInstaller.InstallAsync(_s.RootDir, loader, mc, null, CancellationToken.None);
            if (!cmbVersion.Items.Contains(id)) cmbVersion.Items.Add(id);
            cmbVersion.Text = id;
            MessageBox.Show(this,
                $"{loader} instalado para Minecraft {mc}.\nVersión del perfil: {id}\n\nAl pulsar JUGAR se descargarán sus librerías.",
                "MineLaunch");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "No se pudo instalar " + loader, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            Enabled = true;
            UseWaitCursor = false;
        }
    }

    async Task LoadVersionsAsync()
    {
        try { _all = await MojangApi.ListVersionsAsync(); }
        catch { _all = null; }
        FillVersions();
    }

    void FillVersions()
    {
        string current = cmbVersion.Text;
        var local = new List<string>();
        var vdir = Path.Combine(_s.RootDir, "versions");
        if (Directory.Exists(vdir))
            local = Directory.GetDirectories(vdir).Select(d => Path.GetFileName(d)).ToList();

        IEnumerable<string> items;
        if (_all != null)
        {
            var remote = _all.Where(v => chkSnap.Checked || v.Type == "release").Select(v => v.Id).ToList();
            // versiones instaladas que Mojang no lista (Fabric, Quilt, Alpha/Beta propias...) van primero
            var extra = local.Where(l => !_all.Any(v => v.Id == l)).OrderBy(l => l);
            items = extra.Concat(remote);
        }
        else
        {
            items = local;
        }

        var list = items.ToList();
        cmbVersion.Items.Clear();
        cmbVersion.Items.AddRange(list.Cast<object>().ToArray());

        if (!string.IsNullOrWhiteSpace(current)) cmbVersion.Text = current;
        else if (list.Count > 0) cmbVersion.SelectedIndex = 0;
    }

    void Save()
    {
        if (string.IsNullOrWhiteSpace(txtName.Text))
        {
            MessageBox.Show(this, "Ponle un nombre al perfil.", "Falta un dato");
            return;
        }
        if (string.IsNullOrWhiteSpace(txtGame.Text))
        {
            MessageBox.Show(this, "Elige la carpeta donde el juego guardará sus datos.", "Falta un dato");
            return;
        }
        if (rdoJar.Checked && !File.Exists(txtJar.Text))
        {
            MessageBox.Show(this, "El archivo .jar no existe.", "Falta un dato");
            return;
        }
        if (rdoMojang.Checked && string.IsNullOrWhiteSpace(cmbVersion.Text))
        {
            MessageBox.Show(this, "Elige una versión de Minecraft.", "Falta un dato");
            return;
        }

        _p.Name = txtName.Text.Trim();
        _p.Username = txtUser.Text.Trim();
        _p.IconKey = _iconKey;
        _p.UseCustomJar = rdoJar.Checked;
        _p.VersionId = cmbVersion.Text.Trim();
        _p.JarPath = txtJar.Text.Trim();
        _p.LibsDir = txtLibs.Text.Trim();
        _p.NativesDir = txtNatives.Text.Trim();
        _p.MainClass = txtMain.Text.Trim();
        _p.GameDir = txtGame.Text.Trim();
        _p.JavaPath = txtJava.Text.Trim();
        _p.RamMb = (int)numRam.Value;
        _p.JvmArgs = txtJvm.Text.Trim();

        DialogResult = DialogResult.OK;
        Close();
    }
}
