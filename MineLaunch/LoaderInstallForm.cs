namespace MineLaunch;

/// <summary>Ventana que ejecuta el instalador de Forge/NeoForge y muestra su salida en vivo.</summary>
public class LoaderInstallForm : Form
{
    readonly string _root, _kind, _mc, _maven;

    readonly TextBox _log = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = false
    };
    readonly ProgressBar _pb = new() { Dock = DockStyle.Top, Height = 18, Style = ProgressBarStyle.Marquee };
    readonly Label _status = new() { Dock = DockStyle.Top, Height = 34, Text = "Instalando..." };
    readonly Button _cancel = new() { Text = "Cancelar" };
    CancellationTokenSource _cts;
    bool _done;

    public string ResultId { get; private set; }

    public LoaderInstallForm(string root, string kind, string mc, string mavenVersion)
    {
        _root = root;
        _kind = kind;
        _mc = mc;
        _maven = mavenVersion;

        Text = $"Instalando {(kind == "forge" ? "Forge" : "NeoForge")} para Minecraft {mc}";
        Icon = Program.AppIcon;
        ClientSize = new Size(1200, 700);
        MinimumSize = new Size(800, 400);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Bottom,
            AutoSize = true,
            Padding = new Padding(8)
        };
        row.Controls.Add(_cancel);

        Controls.Add(_log);
        Controls.Add(row);
        Controls.Add(_status);
        Controls.Add(_pb);

        _cancel.Click += (_, _) =>
        {
            if (_done) Close();
            else _cts?.Cancel();
        };
        FormClosing += (_, e) =>
        {
            if (!_done && _cts != null && !_cts.IsCancellationRequested)
            {
                var r = MessageBox.Show(this, "La instalación sigue en curso. ¿Cancelarla?", "MineLaunch",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) { e.Cancel = true; return; }
                _cts.Cancel();
            }
        };
        Shown += async (_, _) => await RunAsync();

        Theme.Apply(this);
    }

    void Log(string line)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { try { BeginInvoke(() => Log(line)); } catch { } return; }
        _log.AppendText(line + "\r\n");
    }

    async Task RunAsync()
    {
        _cts = new CancellationTokenSource();
        try
        {
            ResultId = await LoaderInstaller.InstallForgeAsync(_root, _kind, _mc, _maven, Log, _cts.Token);
            _done = true;
            _pb.Style = ProgressBarStyle.Continuous;
            _pb.Value = 100;
            _status.Text = "Listo: " + ResultId;
            _cancel.Text = "Cerrar";
            await Task.Delay(1200);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (OperationCanceledException)
        {
            Finish("Cancelado.");
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
            Finish("Error. Revisa el registro.");
        }
    }

    void Finish(string text)
    {
        _done = true;
        _pb.Style = ProgressBarStyle.Continuous;
        _pb.Value = 0;
        _status.Text = text;
        _cancel.Text = "Cerrar";
    }
}
