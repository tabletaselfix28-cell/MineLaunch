using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace MineLaunch;

/// <summary>Descarga el .jar de un servidor: Vanilla (Mojang) o Paper.</summary>
public class ServerDownloadForm : Form
{
    readonly string _destDir;
    readonly ComboBox _type = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _version = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly CheckBox _snap = new() { Text = "Incluir snapshots", AutoSize = true };
    readonly Button _go = new() { Text = "Descargar" };
    readonly Button _cancel = new() { Text = "Cerrar", DialogResult = DialogResult.Cancel };
    readonly ProgressBar _pb = new() { Dock = DockStyle.Top, Height = 16, Style = ProgressBarStyle.Continuous };
    readonly Label _status = new() { Text = "Cargando versiones...", AutoSize = false, Dock = DockStyle.Fill };

    List<(string Id, string Type)> _mojang;
    List<string> _paper;
    bool _busy;
    CancellationTokenSource _cts;

    public string ResultJar { get; private set; }
    public int ResultJava { get; private set; }

    public ServerDownloadForm(string destDir)
    {
        _destDir = destDir;
        Text = "Descargar servidor";
        Icon = Program.AppIcon;
        ClientSize = new Size(760, 330);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;

        _type.Items.AddRange(new object[] { "Vanilla (Mojang)", "Paper (rapido, con plugins)" });
        _type.SelectedIndex = 0;

        var g = new FormGrid();
        g.Row("Tipo", _type);
        g.Row("Version", _version, _snap);
        g.Table.Dock = DockStyle.Top;

        var note = new Label
        {
            Text = "El .jar se guarda en la carpeta del servidor y queda seleccionado.\nAl descargarlo aceptas el EULA de Mojang cuando marques la casilla del servidor.",
            Dock = DockStyle.Top,
            Height = 70,
            Tag = "muted"
        };

        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Bottom,
            AutoSize = true,
            Padding = new Padding(8)
        };
        buttons.Controls.Add(_cancel);
        buttons.Controls.Add(_go);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 70, Padding = new Padding(10, 6, 10, 0) };
        bottom.Controls.Add(_status);
        bottom.Controls.Add(_pb);

        Controls.Add(note);
        Controls.Add(g.Table);
        Controls.Add(bottom);
        Controls.Add(buttons);
        CancelButton = _cancel;

        _type.SelectedIndexChanged += async (_, _) => await FillAsync();
        _snap.CheckedChanged += async (_, _) => await FillAsync();
        _go.Click += async (_, _) => await DownloadAsync();
        FormClosing += (_, _) => _cts?.Cancel();
        Shown += async (_, _) => await FillAsync();

        Theme.Apply(this);
    }

    bool IsPaper => _type.SelectedIndex == 1;

    void SetBusy(bool busy, string text = null)
    {
        _busy = busy;
        _go.Enabled = !busy;
        _type.Enabled = !busy;
        _version.Enabled = !busy;
        _pb.Style = busy ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
        if (text != null) _status.Text = text;
    }

    async Task FillAsync()
    {
        if (_busy) return;
        SetBusy(true, "Cargando versiones...");
        try
        {
            _version.Items.Clear();
            if (IsPaper)
            {
                if (_paper == null)
                {
                    var j = JsonNode.Parse(await MojangApi.Http.GetStringAsync("https://fill.papermc.io/v3/projects/paper/versions"));
                    if (j?["versions"] is not JsonArray paperVersions)
                        throw new Exception("Paper devolvió un formato de versiones no válido.");

                    _paper = paperVersions
                        .Select(v => v?["version"]?["id"] is JsonValue id && id.TryGetValue<string>(out var value)
                            ? value
                            : null)
                        .Where(v => !string.IsNullOrWhiteSpace(v))
                        .Distinct()
                        .ToList();
                }
                _version.Items.AddRange(_paper.Cast<object>().ToArray());
            }
            else
            {
                _mojang ??= await MojangApi.ListVersionsAsync();
                var ids = _mojang.Where(v => _snap.Checked || v.Type == "release").Select(v => v.Id);
                _version.Items.AddRange(ids.Cast<object>().ToArray());
            }
            if (_version.Items.Count > 0) _version.SelectedIndex = 0;
            SetBusy(false, "Elige la version y pulsa Descargar.");
        }
        catch (Exception ex) { SetBusy(false, "Error: " + ex.Message); }
    }

    async Task DownloadAsync()
    {
        if (_busy || _version.SelectedItem == null) return;
        string mc = (string)_version.SelectedItem;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        SetBusy(true, "Descargando " + mc + "...");
        try
        {
            Directory.CreateDirectory(_destDir);
            string url, sha1 = null, sha256 = null, file;
            int java = 0;

            if (IsPaper)
            {
                string api = $"https://fill.papermc.io/v3/projects/paper/versions/{mc}";
                var info = JsonNode.Parse(await MojangApi.Http.GetStringAsync(api, ct));
                var builds = info["builds"].AsArray();
                if (builds.Count == 0) throw new Exception("Paper aun no tiene builds para " + mc);
                int build = (int)builds[0];
                var bi = JsonNode.Parse(await MojangApi.Http.GetStringAsync($"{api}/builds/{build}", ct));
                var download = bi["downloads"]?["server:default"];
                if (download == null) throw new Exception("Paper no tiene un archivo de servidor para " + mc);
                url = (string)download["url"];
                file = (string)download["name"] ?? $"paper-{mc}-{build}.jar";
                sha256 = (string)download["checksums"]?["sha256"];
                java = (int?)info["version"]?["java"]?["version"]?["minimum"] ?? 0;
            }
            else
            {
                var m = await MojangApi.GetManifestAsync(ct);
                JsonNode entry = m["versions"].AsArray().FirstOrDefault(v => (string)v["id"] == mc);
                if (entry == null) throw new Exception("Version no encontrada.");
                var vj = JsonNode.Parse(await MojangApi.Http.GetStringAsync((string)entry["url"], ct));
                var srv = vj["downloads"]?["server"];
                if (srv == null) throw new Exception("Esta version no tiene servidor oficial para descargar.");
                url = (string)srv["url"];
                sha1 = (string)srv["sha1"];
                java = (int?)vj["javaVersion"]?["majorVersion"] ?? 0;
                file = $"server-{mc}.jar";
            }

            string dest = Path.Combine(_destDir, file);
            await MojangApi.DownloadAsync(url, dest, sha1, ct);

            if (sha256 != null)
            {
                using var fs = File.OpenRead(dest);
                string h = Convert.ToHexString(SHA256.HashData(fs));
                if (!h.Equals(sha256, StringComparison.OrdinalIgnoreCase))
                {
                    fs.Close();
                    File.Delete(dest);
                    throw new Exception("SHA256 incorrecto, descarga corrupta.");
                }
            }

            ResultJar = dest;
            ResultJava = java;
            SetBusy(false, "Listo: " + file);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (OperationCanceledException) { SetBusy(false, "Cancelado."); }
        catch (Exception ex) { SetBusy(false, "Error: " + ex.Message); }
    }

    static async Task<int> MojangJavaAsync(string mc, CancellationToken ct)
    {
        try
        {
            var m = await MojangApi.GetManifestAsync(ct);
            JsonNode entry = m["versions"].AsArray().FirstOrDefault(v => (string)v["id"] == mc);
            if (entry == null) return 0;
            var vj = JsonNode.Parse(await MojangApi.Http.GetStringAsync((string)entry["url"], ct));
            return (int?)vj["javaVersion"]?["majorVersion"] ?? 0;
        }
        catch { return 0; }
    }
}
