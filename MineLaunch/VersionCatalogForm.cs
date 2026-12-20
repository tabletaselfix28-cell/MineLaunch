using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MineLaunch;

/// <summary>Catalogo oficial de Mojang: descarga el .json (y el .jar) de las versiones que marques.</summary>
public class VersionCatalogForm : Form
{
    readonly Settings _s;

    readonly ComboBox _filter = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly TextBox _search = new() { PlaceholderText = "Buscar version..." };
    readonly Button _load = new() { Text = "Recargar catalogo" };
    readonly Button _all = new() { Text = "Marcar todo" };
    readonly Button _none = new() { Text = "Quitar marcas" };
    readonly ListView _list = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        CheckBoxes = true,
        FullRowSelect = true,
        HideSelection = false
    };
    readonly TextBox _out = new();
    readonly CheckBox _jar = new() { Text = "Descargar tambien el .jar del cliente", AutoSize = true, Checked = true };
    readonly CheckBox _skip = new() { Text = "Saltar lo que ya existe", AutoSize = true, Checked = true };
    readonly Button _download = new() { Text = "Descargar marcadas", Tag = "primary" };
    readonly Button _cancel = new() { Text = "Cancelar", Enabled = false };
    readonly ProgressBar _pb = new() { Dock = DockStyle.Top, Height = 16 };
    readonly Label _status = new() { AutoSize = true, Text = "Pulsa Recargar catalogo." };
    readonly TextBox _log = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Bottom,
        Height = 110
    };

    List<JsonNode> _entries = new();
    CancellationTokenSource _cts;
    bool _busy;

    public VersionCatalogForm(Settings s)
    {
        _s = s;
        Text = "Catalogo de versiones";
        Icon = Program.AppIcon;
        ClientSize = new Size(1300, 860);
        MinimumSize = new Size(1000, 640);
        StartPosition = FormStartPosition.CenterParent;

        _filter.Items.AddRange(new object[] { "Todas", "Release", "Snapshot", "Old Beta", "Old Alpha" });
        _filter.SelectedIndex = 1;
        _out.Text = Path.Combine(s.RootDir, "versions");

        _list.Columns.Add("Version", 260);
        _list.Columns.Add("Tipo", 140);
        _list.Columns.Add("Fecha", 160);

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        top.Controls.AddRange(new Control[] { _load, _filter, _search, _all, _none });
        _search.Width = 300;
        _filter.Width = 180;

        var g = new FormGrid();
        g.Row("Carpeta de salida", _out, FormGrid.Browse(this, _out, true));

        var opts = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        opts.Controls.AddRange(new Control[] { _jar, _skip, _download, _cancel });

        var statusHolder = new Panel { Dock = DockStyle.Bottom, Height = 36, Padding = new Padding(6, 8, 0, 0) };
        statusHolder.Controls.Add(_status);

        // lista llena el centro; abajo salida/opciones/progreso/registro
        var lower = new Panel { Dock = DockStyle.Bottom, Height = 330, Padding = new Padding(6) };
        lower.Controls.Add(_log);
        lower.Controls.Add(statusHolder);
        lower.Controls.Add(_pb);
        lower.Controls.Add(opts);
        lower.Controls.Add(g.Table);

        Controls.Add(_list);
        Controls.Add(lower);
        Controls.Add(top);

        _load.Click += async (_, _) => await LoadCatalogAsync();
        _filter.SelectedIndexChanged += (_, _) => ApplyFilter();
        _search.TextChanged += (_, _) => ApplyFilter();
        _all.Click += (_, _) => { foreach (ListViewItem i in _list.Items) i.Checked = true; };
        _none.Click += (_, _) => { foreach (ListViewItem i in _list.Items) i.Checked = false; };
        _download.Click += async (_, _) => await DownloadAsync();
        _cancel.Click += (_, _) => _cts?.Cancel();
        FormClosing += (_, _) => _cts?.Cancel();
        Shown += async (_, _) => await LoadCatalogAsync();

        Theme.Apply(this);
    }

    async Task LoadCatalogAsync()
    {
        if (_busy) return;
        _busy = true;
        _load.Enabled = false;
        _status.Text = "Descargando catalogo oficial de Mojang...";
        try
        {
            var m = await MojangApi.GetManifestAsync();
            _entries = m["versions"].AsArray().Select(v => (JsonNode)v).ToList();
            ApplyFilter();
            _status.Text = $"Catalogo cargado: {_entries.Count} versiones.";
        }
        catch (Exception ex) { _status.Text = "Error al cargar el catalogo: " + ex.Message; }
        finally { _busy = false; _load.Enabled = true; }
    }

    void ApplyFilter()
    {
        string f = _filter.SelectedItem as string ?? "Todas";
        string q = _search.Text.Trim();

        var checkedIds = _list.CheckedItems.Cast<ListViewItem>().Select(i => i.Text).ToHashSet();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var v in _entries)
        {
            string id = (string)v["id"], type = (string)v["type"];
            bool typeOk = f switch
            {
                "Release" => type == "release",
                "Snapshot" => type == "snapshot",
                "Old Beta" => type == "old_beta",
                "Old Alpha" => type == "old_alpha",
                _ => true
            };
            if (!typeOk) continue;
            if (q.Length > 0 && !id.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;

            var it = new ListViewItem(id) { Tag = v, Checked = checkedIds.Contains(id) };
            it.SubItems.Add(type);
            it.SubItems.Add(((string)v["releaseTime"] ?? "").Split('T')[0]);
            _list.Items.Add(it);
        }
        _list.EndUpdate();
    }

    void Log(string line)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { try { BeginInvoke(() => Log(line)); } catch { } return; }
        _log.AppendText(line + "\r\n");
    }

    async Task DownloadAsync()
    {
        if (_busy) return;
        var selected = _list.Items.Cast<ListViewItem>().Where(i => i.Checked).Select(i => (JsonNode)i.Tag).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Marca al menos una version de la lista.", "MineLaunch");
            return;
        }

        _busy = true;
        _download.Enabled = false;
        _load.Enabled = false;
        _cancel.Enabled = true;
        _pb.Maximum = selected.Count;
        _pb.Value = 0;
        _log.Clear();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        string root = _out.Text.Trim();
        bool wantJar = _jar.Checked, skip = _skip.Checked;
        int done = 0, errors = 0, skipped = 0;
        using var sem = new SemaphoreSlim(6);

        var tasks = selected.Select(async v =>
        {
            string id = (string)v["id"];
            await sem.WaitAsync();
            try
            {
                ct.ThrowIfCancellationRequested();
                string dir = Path.Combine(root, id);
                Directory.CreateDirectory(dir);
                string jsonPath = Path.Combine(dir, id + ".json");
                string jarPath = Path.Combine(dir, id + ".jar");

                JsonNode parsed = null;
                if (skip && File.Exists(jsonPath))
                {
                    parsed = JsonNode.Parse(await File.ReadAllTextAsync(jsonPath, ct));
                }
                else
                {
                    byte[] raw = await MojangApi.Http.GetByteArrayAsync((string)v["url"], ct);
                    string sha = (string)v["sha1"];
                    if (!string.IsNullOrEmpty(sha) &&
                        !Convert.ToHexString(SHA1.HashData(raw)).Equals(sha, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("SHA1 del JSON incorrecto");

                    parsed = JsonNode.Parse(raw);
                    await File.WriteAllTextAsync(jsonPath,
                        parsed.ToJsonString(new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver() }), ct);
                }

                if (wantJar)
                {
                    var client = parsed["downloads"]?["client"];
                    string url = (string)client?["url"];
                    string sha1 = (string)client?["sha1"];
                    if (url == null)
                    {
                        Log($"{id}: no tiene .jar de cliente en Mojang.");
                    }
                    else if (skip && File.Exists(jarPath))
                    {
                        Interlocked.Increment(ref skipped);
                    }
                    else
                    {
                        await MojangApi.DownloadAsync(url, jarPath, sha1, ct);
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Interlocked.Increment(ref errors);
                Log($"ERROR {id}: {ex.Message}");
            }
            finally
            {
                int d = Interlocked.Increment(ref done);
                try
                {
                    BeginInvoke(() =>
                    {
                        _pb.Value = Math.Min(d, _pb.Maximum);
                        _status.Text = $"Procesando {d}/{selected.Count} ({id})...";
                    });
                }
                catch { }
                sem.Release();
            }
        }).ToList();

        await Task.WhenAll(tasks);

        _busy = false;
        _download.Enabled = true;
        _load.Enabled = true;
        _cancel.Enabled = false;
        _status.Text = ct.IsCancellationRequested
            ? "Cancelado."
            : $"Listo: {selected.Count - errors} correctas, {errors} con error. Guardado en {root}";
    }
}
