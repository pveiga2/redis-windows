using System.Drawing;
using System.Windows.Forms;
using RedisManager.Services;

namespace RedisManager.UI;

/// <summary>
/// Shows the outcome of an operation: a headline, an optional warning and
/// the program output (selectable, with a Copy button).
/// </summary>
internal sealed class ResultDialog : Form
{
    public enum Kind { Success, Warning, Error }

    private ResultDialog(string title, Kind kind, string headline, string? warning, string? details)
    {
        Text = title;
        Font = Theme.UiFont;
        Icon = Theme.AppIcon;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        BackColor = Color.White;
        AutoScaleMode = AutoScaleMode.None; // sizes are scaled with Theme.S
        Theme.SetSize(this, 620, details != null ? 420 : 170, minWidth: 420, minHeight: 170);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Padding = new Padding(Theme.S(16)),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var style = kind switch { Kind.Success => Banner.Style.Success, Kind.Warning => Banner.Style.Warning, _ => Banner.Style.Error };
        void AddRow(Control control, RowStyle style)
        {
            layout.RowStyles.Add(style);
            layout.Controls.Add(control, 0, layout.RowStyles.Count - 1);
        }

        AddRow(new Banner(headline, style == Banner.Style.Warning ? Banner.Style.Success : style, bold: true), new RowStyle(SizeType.AutoSize));
        if (!string.IsNullOrWhiteSpace(warning))
            AddRow(new Banner(warning!, Banner.Style.Warning), new RowStyle(SizeType.AutoSize));

        TextBox? output = null;
        if (!string.IsNullOrWhiteSpace(details))
        {
            output = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = Theme.MonoFont,
                BackColor = Theme.WindowBack,
                Dock = DockStyle.Fill,
                Text = details!.Replace("\r\n", "\n").Replace("\n", "\r\n"),
                Margin = new Padding(0, Theme.S(10), 0, 0)
            };
            AddRow(output, new RowStyle(SizeType.Percent, 100));
        }

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, Theme.S(12), 0, 0) };
        var close = new Button { Text = "Close", DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = new Size(Theme.S(88), 0) };
        buttons.Controls.Add(close);
        if (output != null)
        {
            var copy = new Button { Text = "Copy text", AutoSize = true, MinimumSize = new Size(Theme.S(88), 0) };
            copy.Click += (_, _) => CopyToClipboard(headline + (warning != null ? "\r\n" + warning : "") + "\r\n\r\n" + output.Text);
            buttons.Controls.Add(copy);
        }
        if (output == null)
            AddRow(new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty }, new RowStyle(SizeType.Percent, 100));
        AddRow(buttons, new RowStyle(SizeType.AutoSize));
        layout.RowCount = layout.RowStyles.Count;

        Controls.Add(layout);
        layout.Resize += (_, _) => { foreach (var banner in layout.Controls.OfType<Banner>()) banner.Rewrap(); };
        AcceptButton = close;
        CancelButton = close;
        ActiveControl = close; // not the text, which would open with everything selected
    }

    internal static void CopyToClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (Exception)
        {
            // Another program holds the clipboard; nothing else to do.
        }
    }

    public static void Show(IWin32Window? owner, string title, Kind kind, string headline, string? warning = null, string? details = null)
    {
        using var dialog = new ResultDialog(title, kind, headline, warning, details);
        if (owner != null)
            dialog.ShowDialog(owner);
        else
            dialog.ShowDialog();
    }

    public static void Show(IWin32Window? owner, string title, OperationResult result) =>
        Show(owner, title, result.Warning != null ? Kind.Warning : Kind.Success, result.Message, result.Warning, result.Details);

    public static void ShowFailure(IWin32Window? owner, string title, Exception ex) =>
        Show(owner, title, Kind.Error, ex is OperationFailedException ? ex.Message : ServiceOperations.Describe(ex), null,
            (ex as OperationFailedException)?.Details);
}

/// <summary>Shows an unexpected error instead of letting the program crash.</summary>
internal static class ErrorDialog
{
    private static int _showing;

    public static void ShowUnexpected(IWin32Window? owner, Exception ex)
    {
        // One at a time: a failing timer must not stack up dialogs.
        if (Interlocked.Exchange(ref _showing, 1) == 1)
            return;
        try
        {
            ResultDialog.Show(owner, "Redis Manager: unexpected error", ResultDialog.Kind.Error,
                "Something went wrong that Redis Manager did not expect. It keeps running: press F5 to see the current state of the services.",
                null, ex.ToString());
        }
        catch (Exception)
        {
            // Last resort: nothing more can be shown.
        }
        finally
        {
            Interlocked.Exchange(ref _showing, 0);
        }
    }
}
