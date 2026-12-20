using System.Drawing;
using System.ServiceProcess;
using System.Windows.Forms;
using RedisManager.Services;

namespace RedisManager.UI;

/// <summary>
/// The last step before saving: what changes, from what to what, and whether
/// Redis restarts now. Sets <see cref="SavePlan.Restart"/>.
/// </summary>
internal sealed class ReviewChangesForm : Form
{
    private readonly SavePlan _plan;
    private readonly RadioButton _restartNow = new() { AutoSize = true };
    private readonly RadioButton _later = new() { AutoSize = true };

    public ReviewChangesForm(SavePlan plan)
    {
        _plan = plan;
        var running = plan.Service.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;
        var stopFirst = plan.NeedsStopFirst;

        Text = "Review the changes";
        Font = Theme.UiFont;
        Icon = Theme.AppIcon;
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None; // sizes are scaled with Theme.S
        ClientSize = new Size(Theme.S(640), Theme.S(500));
        MinimumSize = new Size(Theme.S(520), Theme.S(420));

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(Theme.S(16)) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Row(Control control, RowStyle style)
        {
            layout.RowStyles.Add(style);
            layout.Controls.Add(control, 0, layout.RowStyles.Count - 1);
        }

        Row(new Label
        {
            Text = $"These settings of {plan.Service.Name} change:",
            AutoSize = true,
            Font = Theme.BoldFont,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, Theme.S(8))
        }, new RowStyle(SizeType.AutoSize));

        var list = new ListView
        {
            View = View.Details,
            FullRowSelect = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            MultiSelect = false
        };
        list.Columns.Add("Setting", Theme.S(170));
        list.Columns.Add("Now", Theme.S(200));
        list.Columns.Add("New", Theme.S(220));
        foreach (var change in plan.Changes)
        {
            var item = new ListViewItem(change.Setting);
            item.SubItems.Add(change.Before);
            item.SubItems.Add(change.After);
            list.Items.Add(item);
        }
        Row(list, new RowStyle(SizeType.Percent, 100));

        var options = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.S(12), 0, 0) };
        if (running)
        {
            _restartNow.Text = "Save and restart Redis now (recommended)";
            _later.Text = "Only save; Redis uses the new settings at its next restart";
            options.Controls.Add(_restartNow);
            options.Controls.Add(Note("Redis saves its data and stops, then starts with the new settings. Connected programs lose their connection for a moment."));
            options.Controls.Add(_later);
            if (stopFirst)
            {
                _later.Enabled = false;
                options.Controls.Add(Note("Not possible for this change: the service reads the address, port and password from redis.conf when it stops Redis, so Redis must be stopped before they change."));
            }
            _restartNow.Checked = true;
        }
        else
        {
            _restartNow.Text = "Save and start the service";
            _later.Text = "Only save; the service stays stopped";
            options.Controls.Add(_restartNow);
            if (plan.Service.StartMode == StartMode.Disabled)
            {
                _restartNow.Enabled = false;
                options.Controls.Add(Note("The service is disabled, so it can't be started. Change its start type first."));
            }
            options.Controls.Add(_later);
            _later.Checked = true;
        }
        Row(options, new RowStyle(SizeType.AutoSize));

        Row(new Banner(
            $"A copy of the current file is kept as {Path.GetFileName(plan.ConfigFile)}.<date>.bak in the same folder. " +
            "If Redis does not start with the new settings, Redis Manager puts that copy back and starts Redis again.",
            Banner.Style.Info) { Margin = new Padding(0, Theme.S(10), 0, 0) }, new RowStyle(SizeType.AutoSize));

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.S(12), 0, 0) };
        var back = new Button { Text = "Back", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(Theme.S(88), 0) };
        var save = new Button { Text = "Save", AutoSize = true, MinimumSize = new Size(Theme.S(88), 0) };
        save.Click += (_, _) =>
        {
            _plan.Restart = _restartNow.Checked;
            DialogResult = DialogResult.OK;
            Close();
        };
        buttons.Controls.Add(back);
        buttons.Controls.Add(save);
        Row(buttons, new RowStyle(SizeType.AutoSize));
        layout.RowCount = layout.RowStyles.Count;

        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = back;
        layout.Resize += (_, _) =>
        {
            foreach (var banner in layout.Controls.OfType<Banner>())
                banner.Rewrap();
            var width = Math.Max(Theme.S(200), layout.ClientSize.Width - layout.Padding.Horizontal - Theme.S(24));
            foreach (var label in options.Controls.OfType<Label>())
                label.MaximumSize = new Size(width, 0);
        };
    }

    private static Label Note(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Theme.MutedText,
        UseMnemonic = false,
        MaximumSize = new Size(Theme.S(560), 0),
        Margin = new Padding(Theme.S(20), 0, 0, Theme.S(8))
    };
}
