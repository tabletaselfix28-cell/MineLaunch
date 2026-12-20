namespace MineLaunch;

/// <summary>Rejilla de 3 columnas (etiqueta, campo, boton) para formularios.</summary>
public class FormGrid
{
    public readonly TableLayoutPanel Table;
    int _row;

    public FormGrid()
    {
        Table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        Table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
    }

    public Label Row(string label, Control c, Control extra = null)
    {
        Table.RowCount = _row + 1;
        Table.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 10, 3) };
        Table.Controls.Add(lbl, 0, _row);
        c.Dock = DockStyle.Fill;
        c.Margin = new Padding(3, 4, 3, 4);
        Table.Controls.Add(c, 1, _row);
        if (extra != null)
        {
            extra.Anchor = AnchorStyles.Left;
            Table.Controls.Add(extra, 2, _row);
        }
        _row++;
        return lbl;
    }

    public void Full(Control c, int topMargin = 10)
    {
        Table.RowCount = _row + 1;
        Table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        c.Margin = new Padding(3, topMargin, 3, 3);
        Table.Controls.Add(c, 0, _row);
        Table.SetColumnSpan(c, 3);
        _row++;
    }

    public static Button Browse(IWin32Window owner, TextBox t, bool folder, string filter = null)
    {
        var b = new Button { Text = "..." };
        b.Click += (_, _) =>
        {
            if (folder)
            {
                using var d = new FolderBrowserDialog { Description = "Elige una carpeta" };
                if (Directory.Exists(t.Text)) d.SelectedPath = t.Text;
                if (d.ShowDialog(owner) == DialogResult.OK) t.Text = d.SelectedPath;
            }
            else
            {
                using var d = new OpenFileDialog { Filter = filter ?? "Todos|*.*" };
                if (d.ShowDialog(owner) == DialogResult.OK) t.Text = d.FileName;
            }
        };
        return b;
    }
}

public static class Dialogs
{
    static Form Base(string title, int w, int h) => new Form
    {
        Text = title,
        ClientSize = new Size(w, h),
        StartPosition = FormStartPosition.CenterParent,
        FormBorderStyle = FormBorderStyle.FixedDialog,
        MaximizeBox = false,
        MinimizeBox = false,
        ShowInTaskbar = false,
        Icon = Program.AppIcon
    };

    public static string Input(IWin32Window owner, string title, string label, string initial = "")
    {
        using var f = Base(title, 760, 170);
        var l = new Label { Text = label, AutoSize = true, Left = 12, Top = 12 };
        var t = new TextBox { Left = 12, Top = 52, Width = 736, Text = initial };
        var ok = new Button { Text = "Aceptar", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel };
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Bottom,
            AutoSize = true,
            Padding = new Padding(8)
        };
        row.Controls.Add(cancel);
        row.Controls.Add(ok);
        f.Controls.AddRange(new Control[] { l, t, row });
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        Theme.Apply(f);
        return f.ShowDialog(owner) == DialogResult.OK ? t.Text.Trim() : null;
    }

    public static string Pick(IWin32Window owner, string title, List<string> items)
    {
        using var f = Base(title, 560, 420);
        var lb = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
        lb.Items.AddRange(items.Cast<object>().ToArray());
        if (lb.Items.Count > 0) lb.SelectedIndex = 0;
        var ok = new Button { Text = "Aceptar", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel };
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Bottom,
            AutoSize = true,
            Padding = new Padding(8)
        };
        row.Controls.Add(cancel);
        row.Controls.Add(ok);
        lb.DoubleClick += (_, _) => { if (lb.SelectedItem != null) f.DialogResult = DialogResult.OK; };
        f.Controls.Add(lb);
        f.Controls.Add(row);
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        Theme.Apply(f);
        return f.ShowDialog(owner) == DialogResult.OK ? lb.SelectedItem as string : null;
    }
}
