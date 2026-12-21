using System.Drawing;
using System.Windows.Forms;

namespace RedisManager.UI;

/// <summary>A tinted message box with a coloured stripe on the left; wraps its text.</summary>
internal sealed class Banner : TableLayoutPanel
{
    public enum Style { Success, Info, Warning, Error }

    private readonly Panel _stripe;
    private readonly Label _label;

    /// <summary>Width that a control next to this banner takes from the parent.</summary>
    public int ReservedWidth { get; set; }

    public Banner(string text = "", Style style = Style.Info, bool bold = false)
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Fill;
        ColumnCount = 2;
        RowCount = 1;
        Margin = new Padding(0, 0, 0, Theme.S(6));
        Padding = Padding.Empty;
        ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.S(4)));
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Small on purpose: a Panel is 100 px high by default, and the
        // auto-sized row would take that height instead of the text's.
        _stripe = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Size = new Size(Theme.S(4), 1) };
        _label = new Label
        {
            AutoSize = true,
            Font = bold ? Theme.BoldFont : Theme.UiFont,
            ForeColor = Color.FromArgb(31, 35, 40),
            Margin = new Padding(Theme.S(10), Theme.S(7), Theme.S(8), Theme.S(7)),
            UseMnemonic = false
        };
        Controls.Add(_stripe, 0, 0);
        Controls.Add(_label, 1, 0);
        SetMessage(text, style);
    }

    public void SetMessage(string text, Style style)
    {
        _label.Text = text;
        _stripe.BackColor = style switch
        {
            Style.Success => Theme.Running,
            Style.Warning => Theme.Pending,
            Style.Error => Theme.Failed,
            _ => Color.FromArgb(9, 105, 218)
        };
        BackColor = style switch
        {
            Style.Success => Theme.OkBack,
            Style.Warning => Theme.WarningBack,
            Style.Error => Theme.ErrorBack,
            _ => Color.FromArgb(232, 241, 253)
        };
        Wrap();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Wrap();
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        Wrap();
    }

    /// <summary>Wraps the text at the width the parent gives this banner.</summary>
    private void Wrap()
    {
        var available = Parent != null ? Parent.ClientSize.Width - Parent.Padding.Horizontal - Margin.Horizontal - ReservedWidth : Width;
        var width = Math.Max(Theme.S(120), available - Theme.S(4) - _label.Margin.Horizontal);
        if (_label.MaximumSize.Width != width)
            _label.MaximumSize = new Size(width, 0);
    }

    public void Rewrap() => Wrap();
}
