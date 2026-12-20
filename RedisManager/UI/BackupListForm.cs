using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using RedisManager.Services;

namespace RedisManager.UI;

/// <summary>The backups of a redis.conf that the settings window made, newest first.</summary>
internal sealed class BackupListForm : Form
{
    private readonly ListView _list = new();
    private readonly Button _restore = new() { Text = "Restore...", AutoSize = true };
    private readonly Button _view = new() { Text = "Open in Notepad", AutoSize = true };

    public ConfigSaver.Backup? Selected { get; private set; }

    public BackupListForm(string configFile)
    {
        Text = "Restore a backup";
        Font = Theme.UiFont;
        Icon = Theme.AppIcon;
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None; // sizes are scaled with Theme.S
        ClientSize = new Size(Theme.S(560), Theme.S(380));
        MinimumSize = new Size(Theme.S(440), Theme.S(300));

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(Theme.S(16)) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label
        {
            Text = $"Copies of {configFile} made each time settings were saved here (the newest {ConfigSaver.BackupsKept} are kept). " +
                   "Restoring one makes a backup of the current file first.",
            AutoSize = true,
            ForeColor = Theme.MutedText,
            UseMnemonic = false,
            MaximumSize = new Size(Theme.S(520), 0),
            Margin = new Padding(0, 0, 0, Theme.S(10))
        }, 0, 0);

        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.MultiSelect = false;
        _list.HideSelection = false;
        _list.Dock = DockStyle.Fill;
        _list.BorderStyle = BorderStyle.FixedSingle;
        _list.Columns.Add("Saved", Theme.S(170));
        _list.Columns.Add("File", Theme.S(270));
        _list.Columns.Add("Size", Theme.S(70), HorizontalAlignment.Right);
        foreach (var backup in ConfigSaver.ListBackups(configFile))
        {
            var item = new ListViewItem(backup.Time.ToString("yyyy-MM-dd  HH:mm:ss", CultureInfo.InvariantCulture)) { Tag = backup };
            item.SubItems.Add(Path.GetFileName(backup.Path));
            item.SubItems.Add($"{Math.Max(1, backup.Size / 1024)} KB");
            _list.Items.Add(item);
        }
        _list.SelectedIndexChanged += (_, _) => _restore.Enabled = _view.Enabled = _list.SelectedItems.Count > 0;
        _list.DoubleClick += (_, _) => Choose();
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_list, 0, 1);

        var empty = _list.Items.Count == 0;
        if (empty)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Banner("No backups yet. Redis Manager makes one each time you save settings.", Banner.Style.Info) { Margin = new Padding(0, Theme.S(8), 0, 0) }, 0, 2);
        }

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.S(12), 0, 0) };
        var close = new Button { Text = "Close", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(Theme.S(88), 0) };
        _restore.MinimumSize = new Size(Theme.S(88), 0);
        _restore.Click += (_, _) => Choose();
        _view.Click += (_, _) =>
        {
            if (_list.SelectedItems.Count > 0 && _list.SelectedItems[0].Tag is ConfigSaver.Backup backup)
            {
                try { Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), RedisPaths.QuoteArgument(backup.Path))?.Dispose(); }
                catch (Exception ex) { ResultDialog.ShowFailure(this, "Open in Notepad", ex); }
            }
        };
        buttons.Controls.Add(close);
        buttons.Controls.Add(_restore);
        buttons.Controls.Add(_view);
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(buttons, 0, layout.RowStyles.Count - 1);
        layout.RowCount = layout.RowStyles.Count;
        Controls.Add(layout);
        CancelButton = close;
        layout.Resize += (_, _) => { foreach (var banner in layout.Controls.OfType<Banner>()) banner.Rewrap(); };

        if (!empty)
            _list.Items[0].Selected = true;
        _restore.Enabled = _view.Enabled = !empty;
    }

    private void Choose()
    {
        if (_list.SelectedItems.Count == 0 || _list.SelectedItems[0].Tag is not ConfigSaver.Backup backup)
            return;
        Selected = backup;
        DialogResult = DialogResult.OK;
        Close();
    }
}
