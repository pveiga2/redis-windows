using System.Drawing;
using System.Windows.Forms;
using RedisManager.Services;
using RedisService.Native;

namespace RedisManager.UI;

/// <summary>
/// Shows, per folder, whether the service's account may use it, and what Fix
/// access will grant. Returns OK if the user wants the fix; changes nothing itself.
/// </summary>
internal sealed class AccessForm : Form
{
    public AccessForm(RedisServiceInfo service, AccessReport report, bool canChange)
    {
        Text = $"Access: {service.Name}";
        Font = Theme.UiFont;
        Icon = Theme.AppIcon;
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None; // sizes are scaled with Theme.S
        ClientSize = new Size(Theme.S(740), Theme.S(500));
        MinimumSize = new Size(Theme.S(560), Theme.S(400));

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(Theme.S(16)) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void AddRow(Control control, RowStyle style)
        {
            layout.RowStyles.Add(style);
            layout.Controls.Add(control, 0, layout.RowStyles.Count - 1);
        }

        var fixable = report.Items.Where(i => i.CanFix).ToList();
        var problems = report.Problems.Count();
        var account = report.Account.Name;
        AddRow(problems > 0
            ? new Banner($"{account}, the Windows account this service runs as, can't use everything it needs.", Banner.Style.Error, bold: true)
            : report.Items.Any(i => i.State == AccessState.NotSure)
                ? new Banner($"Not everything could be checked for {account}, the Windows account this service runs as.", Banner.Style.Warning, bold: true)
                : new Banner($"{account}, the Windows account this service runs as, can use everything it needs.", Banner.Style.Success, bold: true),
            new RowStyle(SizeType.AutoSize));

        var list = new ListView
        {
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false,
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Margin = new Padding(0, 0, 0, Theme.S(8))
        };
        var dots = new ImageList { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(Theme.S(16), Theme.S(16)) };
        dots.Images.Add("ok", Theme.Dot(Theme.Running));
        dots.Images.Add("problem", Theme.Dot(Theme.Failed));
        dots.Images.Add("unsure", Theme.Dot(Theme.Pending));
        list.SmallImageList = dots;
        Disposed += (_, _) => dots.Dispose();
        list.Columns.Add("What", Theme.S(135));
        list.Columns.Add("Needs to", Theme.S(105));
        list.Columns.Add("Result", Theme.S(90));
        list.Columns.Add("Path", Theme.S(355));
        foreach (var item in report.Items)
        {
            var row = new ListViewItem(char.ToUpperInvariant(item.What[0]) + item.What.Substring(1))
            {
                ImageKey = item.State == AccessState.Ok ? "ok" : item.IsProblem ? "problem" : "unsure"
            };
            row.SubItems.Add(item.NeedText);
            row.SubItems.Add(item.State switch
            {
                AccessState.Ok => "OK",
                AccessState.Blocked => "Blocked",
                AccessState.Missing => "Missing",
                _ => "Can't tell"
            });
            row.SubItems.Add(item.Path);
            list.Items.Add(row);
        }
        AddRow(list, new RowStyle(SizeType.Percent, 45));

        // A text box, so the text can be selected, copied and scrolled.
        var text = new List<string>();
        text.AddRange(report.Items.Where(i => i.State != AccessState.Ok).Select(i => ServiceAccess.Explain(i, report.Account)));
        if (fixable.Count > 0)
        {
            text.Add($"Fix access gives {account} only this:\r\n" + string.Join("\r\n", fixable.Select(Grant)) +
                "\r\nEverything else about the permissions stays as it is. A running Redis is not interrupted.");
            if (!canChange)
                text.Add("Run Redis Manager as administrator to fix this.");
        }
        else if (report.Items.All(i => i.State == AccessState.Ok))
        {
            text.Add("Checked: running the programs, reading the config file, and writing data and logs, including the files that are there now.");
        }
        AddRow(new TextBox
        {
            Text = string.Join("\r\n\r\n", text),
            Multiline = true,
            ReadOnly = true,
            WordWrap = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            BackColor = Theme.WindowBack,
            BorderStyle = BorderStyle.FixedSingle,
            TabStop = false
        }, new RowStyle(SizeType.Percent, 55));

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, Theme.S(12), 0, 0) };
        var close = new Button { Text = "Close", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(Theme.S(88), 0) };
        buttons.Controls.Add(close);
        if (fixable.Count > 0)
        {
            var fix = new Button
            {
                Text = "Fix access",
                DialogResult = DialogResult.OK,
                AutoSize = true,
                MinimumSize = new Size(Theme.S(88), 0),
                Enabled = canChange,
                Image = Theme.Glyph(Theme.GlyphAccess, Theme.IconColor),
                TextImageRelation = TextImageRelation.ImageBeforeText
            };
            buttons.Controls.Add(fix);
            AcceptButton = fix;
        }
        else
        {
            AcceptButton = close;
        }
        AddRow(buttons, new RowStyle(SizeType.AutoSize));
        layout.RowCount = layout.RowStyles.Count;
        Controls.Add(layout);
        layout.Resize += (_, _) => { foreach (var banner in layout.Controls.OfType<Banner>()) banner.Rewrap(); };
        CancelButton = close;
    }

    private static string Grant(AccessItem item)
    {
        var where = item.State == AccessState.Missing || item.BlockedPaths.Contains(item.Path)
            ? item.Path
            : string.Join(", ", item.BlockedPaths.Take(5)) + (item.BlockedPaths.Count > 5 ? $" and {item.BlockedPaths.Count - 5} more files" : "");
        return $"  - {item.NeedText}: {where}" + (item.State == AccessState.Missing ? " (created if needed)" : "");
    }
}
