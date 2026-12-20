using System.Diagnostics;
using System.Text.Json.Nodes;

namespace MineLaunch;

/// <summary>Explorador de mods y recursos: Modrinth, CurseForge, Hangar y GitHub.</summary>
public class ModBrowserForm : Form
{
    (string Label, string Type, string Folder)[] _types = ModSources.TypesFor(ModSources.Modrinth);
    bool _loadingTypes;

    readonly Profile _p;
    readonly Settings _s;
    readonly Action<Profile> _onNewProfile;

    readonly ComboBox _source = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    readonly ComboBox _type = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    readonly Button _cfKey = new() { Text = "Clave CurseForge...", Width = 190, Height = 26, Visible = false };
    readonly TextBox _query = new() { Width = 330, PlaceholderText = "Buscar... (vacío = los más populares)" };
    readonly TextBox _mc = new() { Width = 110 };
    readonly ComboBox _loader = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    readonly Button _search = new() { Text = "Buscar", Width = 80, Height = 26 };
    readonly Button _more = new() { Text = "Cargar más", Width = 90, Height = 26, Enabled = false };
    readonly Button _install = new() { Text = "Instalar seleccionado", Width = 180, Height = 34 };
    readonly Button _openDir = new() { Text = "Abrir carpeta", Width = 120, Height = 34 };
    readonly ListView _list = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        MultiSelect = false,
        HideSelection = false,
        GridLines = true
    };
    readonly ProgressBar _pb = new() { Dock = DockStyle.Top, Height = 16, Style = ProgressBarStyle.Continuous };
    readonly Label _status = new() { Dock = DockStyle.Top, Height = 34, Text = "Listo." };

    int _offset;
    int _total;
    bool _busy;
    CancellationTokenSource _cts;

    public ModBrowserForm(Profile p, Settings s, Action<Profile> onNewProfile)
    {
        _p = p;
        _s = s;
        _onNewProfile = onNewProfile;

        Text = $"Mods y recursos - {p.Name}";
        Icon = Program.AppIcon;
        Size = new Size(1560, 900);
        MinimumSize = new Size(1100, 640);
        StartPosition = FormStartPosition.CenterParent;

        _source.Items.AddRange(ModSources.All);
        _source.SelectedIndex = 0;
        LoadTypes();
        _loader.Items.AddRange(new object[] { "fabric", "quilt", "forge", "neoforge" });

        string vid = LoaderInstaller.ProfileVersionId(p);
        _mc.Text = LoaderInstaller.McVersionOf(vid);
        string guess = LoaderInstaller.LoaderOf(vid) ?? "fabric";
        _loader.SelectedItem = guess;

        _list.Columns.Add("Nombre", 320);
        _list.Columns.Add("Autor", 170);
        _list.Columns.Add("Descargas", 130, HorizontalAlignment.Right);
        _list.Columns.Add("Descripción", 800);

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 8, 6, 6) };
        top.Controls.AddRange(new Control[]
        {
            _source, _type, _query,
            new Label { Text = "Minecraft:", AutoSize = true, Margin = new Padding(8, 6, 0, 0) }, _mc,
            new Label { Text = "Loader:", AutoSize = true, Margin = new Padding(8, 6, 0, 0) }, _loader,
            _search, _more, _cfKey
        });

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(4, 4, 0, 0) };
        buttons.Controls.AddRange(new Control[] { _install, _openDir });
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 150 };
        bottom.Controls.Add(buttons);
        bottom.Controls.Add(_status);
        bottom.Controls.Add(_pb);

        Controls.Add(_list);
        Controls.Add(bottom);
        Controls.Add(top);

        _search.Click += async (_, _) => await SearchAsync(false);
        _more.Click += async (_, _) => await SearchAsync(true);
        _query.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SearchAsync(false); }
        };
        _type.SelectedIndexChanged += (_, _) => { if (!_loadingTypes) UpdateFilters(); };
        _source.SelectedIndexChanged += async (_, _) =>
        {
            LoadTypes();
            UpdateFilters();
            await SearchAsync(false);
        };
        _cfKey.Click += (_, _) => AskCurseForgeKey();
        _install.Click += async (_, _) => await InstallAsync();
        _openDir.Click += (_, _) => OpenFolder();
        _list.DoubleClick += async (_, _) => await InstallAsync();
        FormClosing += (_, _) => _cts?.Cancel();

        Theme.Apply(this);
        UpdateFilters();
        Shown += async (_, _) => await SearchAsync(false);
    }

    string CurrentSource => _source.SelectedItem as string ?? ModSources.Modrinth;
    bool IsModrinth => CurrentSource == ModSources.Modrinth;

    string CurrentType => _types[Math.Max(0, _type.SelectedIndex)].Type;

    void LoadTypes()
    {
        _loadingTypes = true;
        _types = ModSources.TypesFor(CurrentSource);
        _type.Items.Clear();
        foreach (var t in _types) _type.Items.Add(t.Label);
        _type.SelectedIndex = 0;
        _loadingTypes = false;
        if (_list.Columns.Count > 2) _list.Columns[2].Text = CurrentSource == ModSources.GitHub ? "Estrellas" : "Descargas";
        _cfKey.Visible = CurrentSource == ModSources.CurseForge;
    }

    void AskCurseForgeKey()
    {
        string k = Dialogs.Input(this, "Clave de CurseForge",
            "Pega tu clave API (gratis en console.curseforge.com):", _s.CurseForgeKey ?? "");
        if (k == null) return;
        _s.CurseForgeKey = k.Trim();
        Config.Save(_s);
        _status.Text = _s.CurseForgeKey.Length > 0 ? "Clave guardada." : "Clave borrada.";
    }

    void UpdateFilters()
    {
        string t = CurrentType;
        _loader.Enabled = t == "mod";
        _mc.Enabled = t != "modpack" || !IsModrinth;
    }

    void SetBusy(bool busy, string text = null)
    {
        _busy = busy;
        _search.Enabled = !busy;
        _source.Enabled = !busy;
        _install.Enabled = !busy;
        _more.Enabled = !busy && _offset < _total;
        _pb.Style = busy ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
        if (!busy) _pb.Value = 0;
        if (text != null) _status.Text = text;
    }

    void Status(string text)
    {
        if (InvokeRequired) { BeginInvoke(() => _status.Text = text); return; }
        _status.Text = text;
    }

    async Task SearchAsync(bool more)
    {
        if (_busy) return;
        SetBusy(true, "Buscando...");
        _cts = new CancellationTokenSource();
        try
        {
            if (!more) { _offset = 0; _list.Items.Clear(); }

            if (!IsModrinth)
            {
                if (CurrentSource == ModSources.CurseForge && string.IsNullOrWhiteSpace(_s.CurseForgeKey))
                {
                    SetBusy(false, "CurseForge necesita una clave gratuita: pulsa \"Clave CurseForge...\".");
                    return;
                }
                var (found, tot) = await ModSources.SearchAsync(CurrentSource, _query.Text.Trim(), CurrentType,
                    _mc.Text, _loader.Text, _offset, _s.CurseForgeKey, _cts.Token);
                foreach (var h in found)
                {
                    var it = new ListViewItem(h.Title ?? "?");
                    it.SubItems.Add(h.Author ?? "");
                    it.SubItems.Add(FormatCount(h.Downloads));
                    it.SubItems.Add((h.Description ?? "").Replace("\n", " "));
                    it.Tag = h;
                    _list.Items.Add(it);
                }
                _offset += found.Count;
                _total = tot;
                SetBusy(false, $"{_list.Items.Count} de {_total} resultados ({CurrentSource}).");
                return;
            }

            var res = await ModrinthApi.SearchAsync(_query.Text.Trim(), CurrentType, _mc.Text, _loader.Text,
                _offset, _cts.Token);

            var hits = res["hits"].AsArray();
            foreach (var h in hits)
            {
                var it = new ListViewItem((string)h["title"] ?? "?");
                it.SubItems.Add((string)h["author"] ?? "");
                it.SubItems.Add(FormatCount((long?)h["downloads"] ?? 0));
                it.SubItems.Add(((string)h["description"] ?? "").Replace("\n", " "));
                it.Tag = h;
                _list.Items.Add(it);
            }
            _offset += hits.Count;
            _total = (int?)res["total_hits"] ?? 0;
            SetBusy(false, $"{_list.Items.Count} de {_total} resultados.");
        }
        catch (OperationCanceledException) { SetBusy(false, "Cancelado."); }
        catch (Exception ex) { SetBusy(false, "Error: " + ex.Message); }
    }

    static string FormatCount(long n) =>
        n >= 1_000_000 ? $"{n / 1_000_000.0:0.#}M" : n >= 1_000 ? $"{n / 1_000.0:0.#}k" : n.ToString();

    async Task InstallAsync()
    {
        if (_busy || _list.SelectedItems.Count == 0) return;
        var tag = _list.SelectedItems[0].Tag;
        var other = tag as SourceHit;
        var hit = tag as JsonNode;
        string type = (other != null || CurrentType == "plugin") ? CurrentType : ((string)hit["project_type"] ?? CurrentType);
        string id = other?.Id ?? (string)hit["project_id"];
        string title = other?.Title ?? (string)hit["title"];

        if (string.IsNullOrWhiteSpace(_p.GameDir))
        {
            MessageBox.Show(this, "Este perfil no tiene carpeta de juego.", "MineLaunch");
            return;
        }

        string vid = LoaderInstaller.ProfileVersionId(_p);
        if (type == "mod" && LoaderInstaller.LoaderOf(vid) == null)
        {
            var r = MessageBox.Show(this,
                "Este perfil es Minecraft sin cargador de mods (vanilla), así que el mod no se cargará.\n\n" +
                "Para usar mods: Editar perfil > Instalar Fabric, Quilt, Forge o NeoForge.\n\n¿Descargar el mod de todos modos?",
                "Perfil sin Fabric/Quilt", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) return;
        }

        string mc = _mc.Text.Trim();
        string loader = _loader.Text;

        string destDir = null;
        if (type == "datapack")
        {
            destDir = PickWorldDatapacks();
            if (destDir == null) return;
        }
        else if (type == "plugin")
        {
            destDir = PickServerPlugins();
            if (destDir == null) return;
        }
        else if (type != "modpack")
        {
            string folder = _types.First(t => t.Type == type).Folder;
            destDir = Path.Combine(_p.GameDir, folder);
        }

        SetBusy(true, "Instalando " + title + "...");
        _cts = new CancellationTokenSource();
        try
        {
            Directory.CreateDirectory(_p.GameDir);

            if (other != null)
            {
                int n = await ModSources.InstallAsync(other, type, mc, loader, destDir,
                    _s.CurseForgeKey, Status, _cts.Token);
                SetBusy(false, $"Instalado: {title} ({n} archivo(s)) desde {CurrentSource}.");
            }
            else if (type == "modpack")
            {
                await InstallModpackAsync(id, title);
            }
            else
            {
                int n = await ModrinthApi.InstallProjectAsync(id, type, mc, loader, destDir,
                    new HashSet<string>(), Status, _cts.Token);
                string extra = type == "shader"
                    ? " Los shaders necesitan Iris (Fabric/Quilt) u OptiFine para funcionar."
                    : "";
                SetBusy(false, $"Instalado: {title} ({n} archivo(s)).{extra}");
            }
        }
        catch (OperationCanceledException) { SetBusy(false, "Cancelado."); }
        catch (Exception ex)
        {
            SetBusy(false, "Error: " + ex.Message);
            MessageBox.Show(this, ex.Message, "No se pudo instalar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    async Task InstallModpackAsync(string projectId, string title)
    {
        var ver = await ModrinthApi.LatestVersionAsync(projectId, "modpack", null, null, _cts.Token);
        if (ver == null) throw new Exception("El modpack no tiene versiones disponibles.");

        string tmpDir = Path.Combine(Path.GetTempPath(), "MineLaunch");
        Directory.CreateDirectory(tmpDir);
        string file = await ModrinthApi.DownloadVersionFileAsync(ver, tmpDir, Status, _cts.Token);

        try
        {
            var np = await ModpackInstaller.InstallAsync(file, _s, Status,
                (pct, text) => Status(text), _cts.Token);
            _onNewProfile(np);
            SetBusy(false, $"Modpack \"{title}\" instalado como perfil nuevo.");
            MessageBox.Show(this,
                $"Listo. Se creó el perfil \"{np.Name}\" con su propia carpeta:\n{np.GameDir}\n\n" +
                "Cierra esta ventana, selecciónalo y pulsa JUGAR (la primera vez descarga el juego).",
                "Modpack instalado");
        }
        finally
        {
            try { File.Delete(file); } catch { }
        }
    }

    string PickWorldDatapacks()
    {
        string saves = Path.Combine(_p.GameDir, "saves");
        var worlds = Directory.Exists(saves)
            ? Directory.GetDirectories(saves).Select(d => Path.GetFileName(d)).ToList()
            : new List<string>();
        if (worlds.Count == 0)
        {
            MessageBox.Show(this,
                "Este perfil aún no tiene mundos. Crea uno en el juego o impórtalo con Importar mapa...",
                "Data packs");
            return null;
        }
        string w = Dialogs.Pick(this, "¿En qué mundo instalar el data pack?", worlds);
        return w == null ? null : Path.Combine(saves, w, "datapacks");
    }

    string PickServerPlugins()
    {
        if (_s.Servers.Count == 0)
        {
            MessageBox.Show(this,
                "Los plugins van en la carpeta de un servidor. Crea uno primero en Servidores...",
                "Plugins");
            return null;
        }
        string name = Dialogs.Pick(this, "¿En qué servidor instalar el plugin?", _s.Servers.Select(x => x.Name).ToList());
        if (name == null) return null;
        var sv = _s.Servers.First(x => x.Name == name);
        if (string.IsNullOrWhiteSpace(sv.WorkDir))
        {
            MessageBox.Show(this, "Ese servidor no tiene carpeta de trabajo.", "Plugins");
            return null;
        }
        return Path.Combine(sv.WorkDir, "plugins");
    }

    void OpenFolder()
    {
        try
        {
            string t = CurrentType;
            string folder = _types.First(x => x.Type == t).Folder;
            string dir = string.IsNullOrEmpty(folder) ? _p.GameDir : Path.Combine(_p.GameDir, folder);
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }
}
