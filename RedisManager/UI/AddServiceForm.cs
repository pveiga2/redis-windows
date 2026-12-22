using System.Drawing;
using System.Windows.Forms;
using RedisManager.Services;
using RedisService.Native;

namespace RedisManager.UI;

/// <summary>
/// Asks for the settings of a new Redis service, checks them as they are
/// typed and shows the exact RedisService.exe command it will run.
/// </summary>
internal sealed class AddServiceForm : Form
{
    private readonly IReadOnlyList<RedisServiceInfo> _redisServices;
    private readonly HashSet<string> _allServiceNames;
    private readonly HashSet<int> _listeningPorts;
    private readonly string? _template = ServiceSetup.DefaultConfigTemplate;

    private readonly TextBox _name = new();
    private readonly TextBox _displayName = new();
    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535 };
    private readonly TextBox _config = new();
    private readonly Label _configNote = new() { AutoSize = true, ForeColor = Theme.MutedText, UseMnemonic = false };
    private readonly TextBox _data = new();
    private readonly TextBox _logs = new();
    private readonly ComboBox _startMode = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _account = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _startNow = new() { Text = "Start the service now", AutoSize = true };
    private readonly TextBox _command = new()
    {
        Multiline = true, ReadOnly = true, WordWrap = true, ScrollBars = ScrollBars.Vertical,
        Font = Theme.MonoFont, BackColor = Theme.WindowBack
    };
    private readonly Banner _messages = new();
    private readonly Button _install = new() { Text = "Install", AutoSize = true };

    // Fields the user typed in stop following the service name.
    private bool _displayEdited, _configEdited, _dataEdited, _logsEdited, _filling;

    public InstallRequest? Request { get; private set; }

    private sealed class AccountChoice(string text, string? value)
    {
        public string Text { get; } = text;
        /// <summary>The RedisService --account value; null for the virtual account.</summary>
        public string? Value { get; } = value;
    }

    private static readonly AccountChoice[] Accounts =
    [
        new("Its own virtual account, NT SERVICE\\<name> (recommended)", null),
        new("Local Service", "LocalService"),
        new("Network Service", "NetworkService"),
        new("Local System (full control of this PC)", "LocalSystem"),
    ];

    private static readonly StartMode[] StartModes = [StartMode.Automatic, StartMode.AutomaticDelayed, StartMode.Manual, StartMode.Disabled];

    public AddServiceForm(IReadOnlyList<RedisServiceInfo> redisServices, IEnumerable<string> allServiceNames)
    {
        _redisServices = redisServices;
        _allServiceNames = new HashSet<string>(allServiceNames, StringComparer.OrdinalIgnoreCase);
        _listeningPorts = ServiceSetup.ListeningPorts();

        Text = "Add a Redis service";
        Font = Theme.UiFont;
        Icon = Theme.AppIcon;
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None; // sizes are scaled with Theme.S
        Theme.SetSize(this, 720, 680, minWidth: 600, minHeight: 560);

        BuildLayout();
        FillDefaults();
        HookEvents();
        CheckInput(out _);
    }

    private void BuildLayout()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            Padding = new Padding(Theme.S(18), Theme.S(14), Theme.S(18), 0),
            AutoScroll = true
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var row = 0;
        var fieldMargin = new Padding(Theme.S(3), Theme.S(4), Theme.S(3), Theme.S(4));
        void Add(Control control, int column, int span = 1)
        {
            grid.Controls.Add(control, column, row);
            if (span > 1)
                grid.SetColumnSpan(control, span);
        }
        void Field(string label, Control input, Button? browse = null, string? tip = null)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var caption = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = fieldMargin, Padding = new Padding(0, 0, Theme.S(10), 0) };
            Add(caption, 0);
            input.Dock = DockStyle.Fill;
            input.Margin = fieldMargin;
            Add(input, 1, browse == null ? 2 : 1);
            if (browse != null)
            {
                browse.Margin = fieldMargin;
                Add(browse, 2);
            }
            if (tip != null)
            {
                var toolTip = new ToolTip();
                toolTip.SetToolTip(caption, tip);
                toolTip.SetToolTip(input, tip);
            }
            row++;
        }
        void Full(Control control)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            control.Dock = DockStyle.Fill;
            Add(control, 0, 3);
            row++;
        }

        var intro = new Label
        {
            Text = $"Adds a Windows service that runs Redis with RedisService.exe from {ServiceSetup.ProgramFolder}. Each service needs its own port and data folder.",
            AutoSize = true,
            ForeColor = Theme.MutedText,
            UseMnemonic = false,
            MaximumSize = new Size(Theme.S(660), 0),
            Margin = new Padding(Theme.S(3), 0, Theme.S(3), Theme.S(10))
        };
        Full(intro);

        Field("Service name", _name, tip: "The Windows service name, used by sc.exe and in scripts. Letters, digits, - and _ are safest.");
        Field("Display name", _displayName, tip: "The name shown in the Services console.");
        _port.Width = Theme.S(100);
        _port.Dock = DockStyle.None;
        Field("Port", _port, tip: "The TCP port Redis listens on (--port). Each service needs a different one.");
        _port.Dock = DockStyle.None;
        _port.Anchor = AnchorStyles.Left;

        Field("Config file", _config, BrowseButton(() => BrowseFile(_config)),
            "The redis.conf this service reads. If it does not exist yet, it is created as a copy of the redis.conf next to RedisManager.exe, so updating the program files never overwrites it.");
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _configNote.Margin = new Padding(Theme.S(3), 0, Theme.S(3), Theme.S(6));
        grid.Controls.Add(_configNote, 1, row);
        grid.SetColumnSpan(_configNote, 2);
        row++;

        Field("Data folder", _data, BrowseButton(() => BrowseFolder(_data)),
            "Where Redis keeps dump.rdb and append-only files (--dir). The service account gets write access to it.");
        Field("Log folder", _logs, BrowseButton(() => BrowseFolder(_logs)),
            "Log files of RedisService and Redis's output (--log-dir). Leave empty for no log files.");

        foreach (var mode in StartModes)
            _startMode.Items.Add(RedisServiceInfo.StartModeName(mode));
        Field("Start type", _startMode);
        foreach (var account in Accounts)
            _account.Items.Add(account.Text);
        Field("Runs as", _account, tip: "The Windows account the service runs as. Its own virtual account can only reach the folders above.");

        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _startNow.Margin = new Padding(Theme.S(3), Theme.S(4), Theme.S(3), Theme.S(8));
        grid.Controls.Add(_startNow, 1, row);
        grid.SetColumnSpan(_startNow, 2);
        row++;

        var commandCaption = new Label { Text = "Command it runs", AutoSize = true, Font = Theme.BoldFont, Margin = new Padding(Theme.S(3), Theme.S(6), Theme.S(3), Theme.S(2)) };
        Full(commandCaption);
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(70)));
        _command.Dock = DockStyle.Fill;
        _command.Margin = new Padding(Theme.S(3), 0, Theme.S(3), Theme.S(8));
        grid.Controls.Add(_command, 0, row);
        grid.SetColumnSpan(_command, 2);
        var copy = new Button { Text = "Copy", AutoSize = true, Image = Theme.Glyph(Theme.GlyphCopy, Theme.IconColor), TextImageRelation = TextImageRelation.ImageBeforeText, Anchor = AnchorStyles.Top };
        copy.Click += (_, _) => ResultDialog.CopyToClipboard(_command.Text);
        grid.Controls.Add(copy, 2, row);
        row++;

        // Takes the space left below the last field. Not a percentage row: with
        // one, a small window gets no scroll bar, or one into empty space.
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(new Panel { Margin = Padding.Empty, Height = 1 }, 0, row);
        row++;

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.S(8), 0, 0) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(Theme.S(88), 0) };
        _install.MinimumSize = new Size(Theme.S(88), 0);
        _install.Image = Theme.Glyph(Theme.GlyphAdd, Theme.IconColor);
        _install.TextImageRelation = TextImageRelation.ImageBeforeText;
        _install.Click += (_, _) => OnInstall();
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_install);
        grid.RowCount = row;

        // Below the fields, not among them: on a small screen the fields
        // scroll, and what is wrong and the buttons stay in view.
        var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1, Padding = new Padding(Theme.S(18), 0, Theme.S(18), Theme.S(12)) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.Controls.Add(_messages, 0, 0);
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.Controls.Add(buttons, 0, 1);
        footer.RowCount = 2;
        footer.Resize += (_, _) => _messages.Rewrap();

        // Docking order: the last control added is placed first.
        Controls.Add(grid);
        Controls.Add(footer);
        AcceptButton = _install;
        CancelButton = cancel;
        grid.Resize += (_, _) =>
        {
            intro.MaximumSize = new Size(Math.Max(Theme.S(200), grid.ClientSize.Width - grid.Padding.Horizontal - Theme.S(10)), 0);
        };
    }

    private static Button BrowseButton(Action onClick)
    {
        var button = new Button { Text = "Browse...", AutoSize = true };
        button.Click += (_, _) => onClick();
        return button;
    }

    private void FillDefaults()
    {
        _filling = true;
        try
        {
            var name = "Redis";
            for (var i = 2; _allServiceNames.Contains(name); i++)
                name = "Redis" + i;
            _name.Text = name;

            var port = 6379;
            while (port < 65535 && (_listeningPorts.Contains(port) || _redisServices.Any(s => s.Port == port)))
                port++;
            _port.Value = port;

            _startMode.SelectedIndex = 0;
            _account.SelectedIndex = 0;
            FollowName();
        }
        finally
        {
            _filling = false;
        }
    }

    /// <summary>Display name and folders follow the service name until edited.</summary>
    private void FollowName()
    {
        var name = _name.Text.Trim();
        var safeName = ServiceSetup.ValidateServiceName(name) == null ? name : "Redis";
        var folder = ServiceSetup.DefaultServiceFolder(safeName);
        var wasFilling = _filling;
        _filling = true;
        try
        {
            if (!_displayEdited)
                _displayName.Text = name.Equals("Redis", StringComparison.OrdinalIgnoreCase) || name.Length == 0 ? "Redis Server" : $"Redis Server ({name})";
            if (!_configEdited)
                _config.Text = Path.Combine(folder, "redis.conf");
            if (!_dataEdited)
                _data.Text = Path.Combine(folder, "data");
            if (!_logsEdited)
                _logs.Text = Path.Combine(folder, "logs");
        }
        finally
        {
            _filling = wasFilling;
        }
    }

    private void HookEvents()
    {
        _name.TextChanged += (_, _) => { if (!_filling) FollowName(); Changed(); };
        _displayName.TextChanged += (_, _) => { if (!_filling) _displayEdited = true; Changed(); };
        _config.TextChanged += (_, _) => { if (!_filling) _configEdited = true; Changed(); };
        _data.TextChanged += (_, _) => { if (!_filling) _dataEdited = true; Changed(); };
        _logs.TextChanged += (_, _) => { if (!_filling) _logsEdited = true; Changed(); };
        _port.ValueChanged += (_, _) => Changed();
        _port.TextChanged += (_, _) => Changed();
        _startMode.SelectedIndexChanged += (_, _) => Changed();
        _account.SelectedIndexChanged += (_, _) => Changed();
        _startNow.CheckedChanged += (_, _) => Changed();
    }

    private void Changed()
    {
        if (_filling)
            return;
        CheckInput(out _);
    }

    private StartMode SelectedStartMode => StartModes[Math.Max(0, _startMode.SelectedIndex)];

    private InstallRequest BuildRequest() => new()
    {
        ServiceName = _name.Text.Trim(),
        DisplayName = _displayName.Text.Trim(),
        Port = (int)_port.Value,
        ConfigFile = FullPathOrSame(_config.Text),
        ConfigTemplate = _template,
        DataFolder = FullPathOrSame(_data.Text),
        LogFolder = string.IsNullOrWhiteSpace(_logs.Text) ? null : FullPathOrSame(_logs.Text),
        StartMode = SelectedStartMode,
        Account = Accounts[Math.Max(0, _account.SelectedIndex)].Value,
        StartNow = _startNow.Checked
    };

    private static string FullPathOrSame(string path)
    {
        path = path.Trim().Trim('"');
        try
        {
            return Path.IsPathRooted(path) ? Path.GetFullPath(path) : path;
        }
        catch (Exception)
        {
            return path;
        }
    }

    /// <summary>Checks everything; shows errors and warnings; enables Install.</summary>
    private bool CheckInput(out InstallRequest checkedRequest)
    {
        var request = BuildRequest();
        checkedRequest = request;

        // Automatic services are always started by the install.
        var automatic = request.StartMode is StartMode.Automatic or StartMode.AutomaticDelayed;
        _filling = true;
        try
        {
            _startNow.Enabled = request.StartMode == StartMode.Manual;
            if (automatic)
                _startNow.Checked = true;
            else if (request.StartMode == StartMode.Disabled)
                _startNow.Checked = false;
        }
        finally
        {
            _filling = false;
        }

        var programFolderProblem = ServiceAccess.ProgramFolderProblem(ServiceSetup.ProgramFolder, request.Account, request.ServiceName, WindowsPermissions.Instance);
        var result = InstallCheck.Check(request, new InstallContext
        {
            ProgramFolder = ServiceSetup.ProgramFolder,
            RedisServiceExeExists = File.Exists(ServiceSetup.RedisServiceExe),
            ServiceNames = _allServiceNames,
            RedisServices = _redisServices,
            ListeningPorts = _listeningPorts,
            Template = _template,
            ProgramFolderProblem = programFolderProblem
        }, out var configNote);
        _configNote.Text = configNote;
        var errors = result.Errors;
        var warnings = result.Warnings;

        _command.Text = ServiceSetup.CommandLine(request);

        if (errors.Count > 0)
            _messages.SetMessage(string.Join("\r\n", errors.Concat(warnings)), Banner.Style.Error);
        else if (warnings.Count > 0)
            _messages.SetMessage(string.Join("\r\n", warnings), Banner.Style.Warning);
        else
            _messages.SetMessage((automatic
                ? "Ready. The service is installed and started; Windows also starts it at boot."
                : "Ready.")
                + (programFolderProblem != null
                    ? $" Install also lets the service's account read and run the programs in {ServiceSetup.ProgramFolder}, which it can't do now."
                    : ""), Banner.Style.Success);

        _install.Enabled = errors.Count == 0;
        return errors.Count == 0;
    }

    private void OnInstall()
    {
        if (!CheckInput(out var request))
            return;
        Request = request;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void BrowseFolder(TextBox target)
    {
        using var dialog = new FolderBrowserDialog { ShowNewFolderButton = true, Description = "Choose a folder" };
        var start = ExistingParent(target.Text);
        if (start != null)
            dialog.SelectedPath = start;
        if (dialog.ShowDialog(this) == DialogResult.OK)
            target.Text = dialog.SelectedPath;
    }

    private void BrowseFile(TextBox target)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose the redis.conf for this service",
            Filter = "Redis config files (*.conf)|*.conf|All files (*.*)|*.*",
            CheckFileExists = true
        };
        var start = ExistingParent(target.Text);
        if (start != null)
            dialog.InitialDirectory = start;
        if (dialog.ShowDialog(this) == DialogResult.OK)
            target.Text = dialog.FileName;
    }

    private static string? ExistingParent(string path)
    {
        try
        {
            var current = path.Trim();
            while (!string.IsNullOrEmpty(current) && !Directory.Exists(current))
                current = Path.GetDirectoryName(current);
            return string.IsNullOrEmpty(current) ? null : current;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
