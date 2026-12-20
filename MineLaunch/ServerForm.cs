using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

namespace MineLaunch;

/// <summary>Lanzador de servidores de Minecraft: varios servidores guardados, consola, propiedades y descarga de jars.</summary>
public class ServerForm : Form
{
    readonly Settings _s;

    readonly ListBox _lst = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    readonly Button _new = new() { Text = "Nuevo" };
    readonly Button _del = new() { Text = "Eliminar" };

    readonly TextBox _name = new(), _jar = new(), _dir = new(), _java = new(), _jvm = new(), _args = new();
    readonly NumericUpDown _min = new() { Minimum = 256, Maximum = 131072, Increment = 256, Value = 1024 };
    readonly NumericUpDown _max = new() { Minimum = 256, Maximum = 131072, Increment = 256, Value = 2048 };
    readonly CheckBox _nogui = new() { Text = "Sin ventana (nogui)", AutoSize = true, Checked = true };
    readonly CheckBox _eula = new() { Text = "Acepto el EULA de Mojang (eula=true)", AutoSize = true };

    readonly Button _download = new() { Text = "Descargar servidor..." };
    readonly Button _props = new() { Text = "Propiedades..." };
    readonly Button _openDir = new() { Text = "Abrir carpeta" };
    readonly Button _start = new() { Text = "INICIAR", Tag = "primary" };
    readonly Button _stop = new() { Text = "Detener", Enabled = false };
    readonly Button _kill = new() { Text = "Forzar cierre", Enabled = false };

    readonly RichTextBox _console = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        DetectUrls = false,
        WordWrap = true,
        ScrollBars = RichTextBoxScrollBars.Vertical
    };
    readonly TextBox _cmd = new() { Dock = DockStyle.Fill, Enabled = false };
    readonly Button _send = new() { Text = "Enviar", Enabled = false };
    readonly Label _status = new() { AutoSize = true, Text = "Detenido" };
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };

    readonly List<string> _history = new();
    int _histPos;
    Process _proc;
    DateTime _startedAt;
    ServerProfile _cur;
    bool _loading;

    public ServerForm(Settings s)
    {
        _s = s;
        Text = "Servidores - MineLaunch";
        Icon = Program.AppIcon;
        ClientSize = new Size(1500, 900);
        MinimumSize = new Size(1100, 700);
        StartPosition = FormStartPosition.CenterParent;

        // izquierda: lista
        var left = new Panel { Dock = DockStyle.Left, Width = 320, Padding = new Padding(8) };
        var leftBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        leftBtns.Controls.Add(_new);
        leftBtns.Controls.Add(_del);
        var leftTitle = new Label { Text = "Servidores", Dock = DockStyle.Top, Height = 40, Tag = "big" };
        left.Controls.Add(_lst);
        left.Controls.Add(leftBtns);
        left.Controls.Add(leftTitle);

        // derecha: configuracion
        var g = new FormGrid();
        g.Row("Nombre", _name);
        g.Row("Servidor .jar", _jar, FormGrid.Browse(this, _jar, false, "Servidor (.jar)|*.jar|Todos|*.*"));
        g.Row("Carpeta del servidor", _dir, FormGrid.Browse(this, _dir, true));
        g.Row("Java (vacio = auto)", _java, FormGrid.Browse(this, _java, false, "java.exe|java.exe|Todos|*.exe"));

        var ram = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        ram.Controls.Add(new Label { Text = "Min", AutoSize = true, Margin = new Padding(0, 8, 4, 0) });
        ram.Controls.Add(_min);
        ram.Controls.Add(new Label { Text = "Max", AutoSize = true, Margin = new Padding(12, 8, 4, 0) });
        ram.Controls.Add(_max);
        ram.Controls.Add(new Label { Text = "MB", AutoSize = true, Margin = new Padding(6, 8, 0, 0) });
        g.Row("RAM", ram);
        ram.Dock = DockStyle.None;

        g.Row("Argumentos JVM", _jvm);
        g.Row("Argumentos del servidor", _args);

        var checks = new FlowLayoutPanel { AutoSize = true };
        checks.Controls.Add(_nogui);
        checks.Controls.Add(_eula);
        g.Row("Opciones", checks);
        checks.Dock = DockStyle.None;

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        actions.Controls.AddRange(new Control[] { _start, _stop, _kill, _download, _props, _openDir });

        var cmdRow = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2 };
        cmdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cmdRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        cmdRow.Controls.Add(_cmd, 0, 0);
        cmdRow.Controls.Add(_send, 1, 0);

        var statusRow = new Panel { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(4, 8, 0, 0) };
        statusRow.Controls.Add(_status);

        var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        right.Controls.Add(_console);       // Fill primero
        right.Controls.Add(cmdRow);
        right.Controls.Add(statusRow);
        right.Controls.Add(actions);
        right.Controls.Add(g.Table);

        Controls.Add(right);
        Controls.Add(left);

        // eventos
        _lst.SelectedIndexChanged += (_, _) => { if (!_loading) { SaveFromUi(); LoadToUi(_lst.SelectedItem as ServerProfile); } };
        _new.Click += (_, _) => NewServer();
        _del.Click += (_, _) => DeleteServer();
        _name.Leave += (_, _) => { SaveFromUi(); RefreshList(_cur?.Id); };
        _start.Click += async (_, _) => await StartAsync();
        _stop.Click += (_, _) => StopServer();
        _kill.Click += (_, _) => KillServer();
        _send.Click += (_, _) => SendCommand();
        _cmd.KeyDown += CmdKeyDown;
        _download.Click += (_, _) => DownloadServer();
        _props.Click += (_, _) => EditProperties();
        _openDir.Click += (_, _) => OpenDir();
        _timer.Tick += (_, _) => UpdateStatus();
        FormClosing += OnClosing;

        Theme.Apply(this);
        _console.Font = Theme.Body;
        RefreshList(null);
        if (_lst.Items.Count == 0) NewServer();
    }

    // ----------------- perfiles -----------------

    void RefreshList(string selectId)
    {
        _loading = true;
        _lst.Items.Clear();
        foreach (var p in _s.Servers) _lst.Items.Add(p);
        var sel = _s.Servers.FirstOrDefault(p => p.Id == selectId) ?? _s.Servers.FirstOrDefault();
        if (sel != null) _lst.SelectedItem = sel;
        _loading = false;
        if (_cur == null || _cur != sel) LoadToUi(sel);
    }

    void NewServer()
    {
        SaveFromUi();
        var p = new ServerProfile { Name = "Servidor " + (_s.Servers.Count + 1) };
        p.WorkDir = Path.Combine(_s.RootDir, "servers", p.Name);
        _s.Servers.Add(p);
        Config.Save(_s);
        RefreshList(p.Id);
        LoadToUi(p);
    }

    void DeleteServer()
    {
        if (_cur == null || IsRunning) return;
        var r = MessageBox.Show(this,
            $"Eliminar el servidor \"{_cur.Name}\" de la lista?\n\nLos archivos y el mundo NO se borran.",
            "Eliminar servidor", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (r != DialogResult.Yes) return;
        _s.Servers.Remove(_cur);
        _cur = null;
        Config.Save(_s);
        RefreshList(null);
        if (_s.Servers.Count == 0) LoadToUi(null);
    }

    void LoadToUi(ServerProfile p)
    {
        _cur = p;
        bool has = p != null;
        foreach (Control c in new Control[] { _name, _jar, _dir, _java, _jvm, _args, _min, _max, _nogui, _eula })
            c.Enabled = has && !IsRunning;
        if (!has) return;
        _name.Text = p.Name;
        _jar.Text = p.JarPath;
        _dir.Text = p.WorkDir;
        _java.Text = p.JavaPath;
        _jvm.Text = p.JvmArgs;
        _args.Text = p.ServerArgs;
        _min.Value = Math.Clamp(p.MinRamMb, (int)_min.Minimum, (int)_min.Maximum);
        _max.Value = Math.Clamp(p.MaxRamMb, (int)_max.Minimum, (int)_max.Maximum);
        _nogui.Checked = p.NoGui;
        _eula.Checked = p.AcceptEula;
    }

    void SaveFromUi()
    {
        var p = _cur;
        if (p == null || !_name.Enabled) return;
        p.Name = string.IsNullOrWhiteSpace(_name.Text) ? p.Name : _name.Text.Trim();
        p.JarPath = _jar.Text.Trim();
        p.WorkDir = _dir.Text.Trim();
        p.JavaPath = _java.Text.Trim();
        p.JvmArgs = _jvm.Text.Trim();
        p.ServerArgs = _args.Text.Trim();
        p.MinRamMb = (int)_min.Value;
        p.MaxRamMb = (int)_max.Value;
        p.NoGui = _nogui.Checked;
        p.AcceptEula = _eula.Checked;
        Config.Save(_s);
    }

    // ----------------- herramientas -----------------

    void DownloadServer()
    {
        if (_cur == null || IsRunning) return;
        SaveFromUi();
        string dir = string.IsNullOrWhiteSpace(_cur.WorkDir)
            ? Path.Combine(_s.RootDir, "servers", _cur.Name)
            : _cur.WorkDir;
        using var f = new ServerDownloadForm(dir);
        if (f.ShowDialog(this) == DialogResult.OK)
        {
            _cur.WorkDir = dir;
            _cur.JarPath = f.ResultJar;
            _cur.JavaMajor = f.ResultJava;
            Config.Save(_s);
            LoadToUi(_cur);
            Log("Servidor descargado: " + f.ResultJar, Theme.Yellow);
        }
    }

    void EditProperties()
    {
        if (_cur == null) return;
        SaveFromUi();
        string dir = _cur.WorkDir;
        if (string.IsNullOrWhiteSpace(dir))
        {
            MessageBox.Show(this, "Elige primero la carpeta del servidor.", "MineLaunch");
            return;
        }
        using var f = new ServerPropertiesForm(dir);
        f.ShowDialog(this);
    }

    void OpenDir()
    {
        if (_cur == null || string.IsNullOrWhiteSpace(_cur.WorkDir)) return;
        try
        {
            Directory.CreateDirectory(_cur.WorkDir);
            Process.Start(new ProcessStartInfo(_cur.WorkDir) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }

    // ----------------- ejecucion -----------------

    bool IsRunning => _proc != null && !_proc.HasExited;

    async Task StartAsync()
    {
        var p = _cur;
        if (p == null || IsRunning) return;
        SaveFromUi();

        if (string.IsNullOrEmpty(p.JarPath) || !File.Exists(p.JarPath))
        {
            MessageBox.Show(this, "Elige un .jar de servidor valido (o usa \"Descargar servidor...\").", "Falta el servidor",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(p.WorkDir)) p.WorkDir = Path.GetDirectoryName(p.JarPath);
        if (p.MinRamMb > p.MaxRamMb)
        {
            MessageBox.Show(this, "La RAM minima no puede ser mayor que la maxima.", "RAM", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try { Directory.CreateDirectory(p.WorkDir); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo crear la carpeta:\n" + ex.Message, "Carpeta", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (p.AcceptEula) EnsureEula(p.WorkDir);

        _start.Enabled = false;
        string java = await Task.Run(() => ResolveJava(p));

        var args = new List<string> { $"-Xms{p.MinRamMb}M", $"-Xmx{p.MaxRamMb}M" };
        args.AddRange(GameLauncher.SplitArgs(p.JvmArgs));
        args.Add("-jar");
        args.Add(p.JarPath);
        if (p.NoGui) args.Add("nogui");
        args.AddRange(GameLauncher.SplitArgs(p.ServerArgs));

        var psi = new ProcessStartInfo(java)
        {
            WorkingDirectory = p.WorkDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        try
        {
            _console.Clear();
            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (_, e) => { if (e.Data != null) Log(e.Data, Classify(e.Data)); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data != null) Log("[ERR] " + e.Data, Classify("[ERR] " + e.Data)); };
            proc.Exited += (_, _) =>
            {
                int code = 0;
                try { code = proc.ExitCode; } catch { }
                try { BeginInvoke(() => OnStopped(code)); } catch { }
            };

            _proc = proc;
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            _startedAt = DateTime.Now;
            _timer.Start();
            SetRunning(true);
            Log("[MineLaunch] Carpeta: " + p.WorkDir, Classify("[MineLaunch]"));
            Log("[MineLaunch] " + java + " " + string.Join(" ", args), Classify("[MineLaunch]"));
        }
        catch (Exception ex)
        {
            SetRunning(false);
            MessageBox.Show(this, "No se pudo iniciar el servidor:\n" + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    string ResolveJava(ServerProfile p)
    {
        if (!string.IsNullOrWhiteSpace(p.JavaPath)) return p.JavaPath;

        int req = p.JavaMajor > 0 ? p.JavaMajor : JavaFromJar(p.JarPath);
        var all = JavaFinder.FindAll();
        if (all.Count == 0) return "java";

        JavaInfo pick = req > 0 ? JavaFinder.Pick(all, req) : null;
        if (pick == null)
        {
            pick = all.Last();   // desconocido: el Java mas nuevo suele servir
            Log($"[MineLaunch] No encontre Java {(req > 0 ? req.ToString() : "exacto")}; uso {pick}.", Classify("[MineLaunch]"));
        }
        else
        {
            Log($"[MineLaunch] Java automatico: {pick}", Classify("[MineLaunch]"));
        }
        return pick.Path;
    }

    /// <summary>Los servidores modernos traen version.json con java_version.</summary>
    static int JavaFromJar(string jar)
    {
        try
        {
            using var z = ZipFile.OpenRead(jar);
            var e = z.GetEntry("version.json");
            if (e == null) return 0;
            using var sr = new StreamReader(e.Open());
            var j = JsonNode.Parse(sr.ReadToEnd());
            return (int?)j["java_version"] ?? 0;
        }
        catch { return 0; }
    }

    void EnsureEula(string dir)
    {
        string path = Path.Combine(dir, "eula.txt");
        try
        {
            if (File.Exists(path))
            {
                string c = File.ReadAllText(path);
                if (c.Contains("eula=false", StringComparison.OrdinalIgnoreCase))
                {
                    File.WriteAllText(path, c.Replace("eula=false", "eula=true", StringComparison.OrdinalIgnoreCase));
                    Log("[MineLaunch] eula.txt actualizado a eula=true.", Classify("[MineLaunch]"));
                }
            }
            else
            {
                File.WriteAllText(path, $"#Aceptado desde MineLaunch\n#{DateTime.Now:yyyy-MM-dd HH:mm:ss}\neula=true\n");
                Log("[MineLaunch] eula.txt creado con eula=true.", Classify("[MineLaunch]"));
            }
        }
        catch (Exception ex) { Log("[MineLaunch] No se pudo escribir eula.txt: " + ex.Message, Classify("[ERR]")); }
    }

    async void StopServer()
    {
        if (!IsRunning) return;
        var proc = _proc;
        try
        {
            Log("[MineLaunch] Enviando \"stop\"...", Classify("[MineLaunch]"));
            proc.StandardInput.WriteLine("stop");
            proc.StandardInput.Flush();
        }
        catch { try { proc.Kill(true); } catch { } return; }

        await Task.Delay(30000);
        try
        {
            if (!proc.HasExited)
            {
                Log("[MineLaunch] No cerro en 30 s: forzando cierre.", Classify("[ERR]"));
                proc.Kill(true);
            }
        }
        catch { }
    }

    void KillServer()
    {
        try { if (IsRunning) _proc.Kill(true); } catch { }
    }

    void OnStopped(int code)
    {
        _timer.Stop();
        Log($"[MineLaunch] El servidor se detuvo (codigo {code}).", Classify("[MineLaunch]"));
        SetRunning(false);
    }

    void SetRunning(bool running)
    {
        _start.Enabled = !running;
        _stop.Enabled = running;
        _kill.Enabled = running;
        _cmd.Enabled = running;
        _send.Enabled = running;
        _lst.Enabled = !running;
        _new.Enabled = !running;
        _del.Enabled = !running;
        _download.Enabled = !running;
        foreach (Control c in new Control[] { _name, _jar, _dir, _java, _jvm, _args, _min, _max, _nogui, _eula })
            c.Enabled = !running && _cur != null;
        UpdateStatus();
        if (running) _cmd.Focus();
    }

    void UpdateStatus()
    {
        if (IsRunning)
        {
            var t = DateTime.Now - _startedAt;
            _status.Text = $"En ejecucion  {(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
            _status.ForeColor = Color.FromArgb(85, 255, 85);
        }
        else
        {
            _status.Text = "Detenido";
            _status.ForeColor = Color.FromArgb(255, 85, 85);
        }
    }

    // ----------------- comandos y consola -----------------

    void CmdKeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            SendCommand();
        }
        else if (e.KeyCode == Keys.Up && _history.Count > 0)
        {
            e.SuppressKeyPress = true;
            _histPos = Math.Max(0, _histPos - 1);
            _cmd.Text = _history[_histPos];
            _cmd.SelectionStart = _cmd.TextLength;
        }
        else if (e.KeyCode == Keys.Down && _history.Count > 0)
        {
            e.SuppressKeyPress = true;
            _histPos = Math.Min(_history.Count, _histPos + 1);
            _cmd.Text = _histPos < _history.Count ? _history[_histPos] : "";
            _cmd.SelectionStart = _cmd.TextLength;
        }
    }

    void SendCommand()
    {
        string cmd = _cmd.Text.Trim();
        if (string.IsNullOrEmpty(cmd) || !IsRunning) return;
        try
        {
            _proc.StandardInput.WriteLine(cmd);
            _proc.StandardInput.Flush();
            Log("> " + cmd, Classify("> "));
            _history.Add(cmd);
            _histPos = _history.Count;
            _cmd.Clear();
        }
        catch (Exception ex) { Log("[MineLaunch] Error al enviar el comando: " + ex.Message, Classify("[ERR]")); }
    }

    static Color Classify(string line)
    {
        if (line.StartsWith("[MineLaunch]")) return Color.FromArgb(85, 255, 255);
        if (line.StartsWith("> ")) return Color.FromArgb(255, 170, 0);
        if (line.Contains("/ERROR]") || line.StartsWith("[ERR]") || line.Contains("Exception")) return Color.FromArgb(255, 85, 85);
        if (line.Contains("/WARN]")) return Color.FromArgb(255, 255, 85);
        if (line.Contains("joined the game") || line.Contains(" Done (")) return Color.FromArgb(85, 255, 85);
        return Color.FromArgb(220, 220, 220);
    }

    void Log(string text, Color color)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { try { BeginInvoke(() => Log(text, color)); } catch { } return; }

        _console.SelectionStart = _console.TextLength;
        _console.SelectionLength = 0;
        _console.SelectionColor = color;
        _console.AppendText(text + "\n");

        if (_console.Lines.Length > 4000)
        {
            _console.Select(0, _console.GetFirstCharIndexFromLine(1000));
            _console.SelectedText = "";
        }
        _console.SelectionStart = _console.TextLength;
        _console.ScrollToCaret();
    }

    // ----------------- cierre -----------------

    void OnClosing(object sender, FormClosingEventArgs e)
    {
        SaveFromUi();
        if (!IsRunning) return;

        var r = MessageBox.Show(this,
            "El servidor sigue en ejecucion. Detenerlo antes de cerrar?\n\nSi (recomendado): guarda el mundo y se cierra.\nNo: cierra esta ventana y el servidor se detiene a la fuerza.",
            "Servidor activo", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);

        if (r == DialogResult.Cancel) { e.Cancel = true; return; }
        try
        {
            if (r == DialogResult.Yes)
            {
                _proc.StandardInput.WriteLine("stop");
                _proc.StandardInput.Flush();
                if (!_proc.WaitForExit(30000)) _proc.Kill(true);
            }
            else
            {
                _proc.Kill(true);
            }
        }
        catch { }
    }
}
