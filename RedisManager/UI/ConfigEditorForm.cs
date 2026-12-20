using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;
using RedisManager.Services;

namespace RedisManager.UI;

/// <summary>
/// The most used redis.conf settings of one service, on tabs, each with a
/// plain explanation. Checks every value as it is changed; Save shows a
/// review of the changes and how they will be applied. Everything else in
/// redis.conf is left exactly as it is.
/// </summary>
internal sealed class ConfigEditorForm : Form
{
    private readonly RedisServiceInfo _service;
    private readonly IReadOnlyList<RedisServiceInfo> _otherServices;
    private readonly HashSet<int> _listeningPorts;
    private readonly long _totalMemory = NativeMethods.TotalPhysicalMemory();
    private readonly byte[] _originalBytes;
    private readonly RedisConfigFile _file;
    private readonly RedisSettings _original;
    private readonly PortMode _portMode;

    private enum PortMode { InConfig, OnCommandLine, Fixed }

    // Connections
    private readonly RadioButton _thisPc = new() { Text = "This PC only (recommended)", AutoSize = true };
    private readonly RadioButton _network = new() { Text = "This PC and other computers on the network", AutoSize = true };
    private readonly RadioButton _customBind = new() { AutoSize = true };
    private readonly CheckedListBox _addresses = new() { CheckOnClick = true, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle };
    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535, Width = Theme.S(90) };
    private readonly NumericUpDown _timeout = new() { Minimum = 0, Maximum = 86400, Width = Theme.S(90) };

    // Password
    private readonly CheckBox _usePassword = new() { Text = "Require a password to connect", AutoSize = true };
    private readonly TextBox _password = new() { UseSystemPasswordChar = true, Font = Theme.MonoFont };
    private readonly TextBox _confirm = new() { UseSystemPasswordChar = true, Font = Theme.MonoFont };
    private readonly CheckBox _showPassword = new() { Text = "Show", AutoSize = true };
    private readonly Button _generate = new() { Text = "Generate a strong password", AutoSize = true };
    private readonly Button _copyPassword = new() { Text = "Copy", AutoSize = true };

    // Memory
    private readonly CheckBox _limitMemory = new() { Text = "Limit the memory Redis may use", AutoSize = true };
    private readonly NumericUpDown _memory = new() { Minimum = 1, Maximum = 1024 * 1024, Width = Theme.S(90) };
    private readonly ComboBox _memoryUnit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(60) };
    private readonly Label _memoryInfo = Help("");
    private readonly ComboBox _policy = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _policyHelp = Help("");

    // Saving data
    private readonly RadioButton _saveNone = new() { Text = "Don't save: a pure cache", AutoSize = true };
    private readonly RadioButton _saveSnapshots = new() { Text = "Snapshots (Redis's default)", AutoSize = true };
    private readonly RadioButton _saveBoth = new() { Text = "Snapshots and a change log (safest)", AutoSize = true };
    private readonly RadioButton _saveCustom = new() { Text = "Change log only (custom setting, kept as it is)", AutoSize = true };
    private readonly Label _snapshotHelp = Help("");

    // General
    private readonly NumericUpDown _databases = new() { Minimum = 1, Maximum = 10000, Width = Theme.S(90) };
    private readonly Label _databasesHelp = Help("");
    private readonly List<int>? _usedDatabases;
    private readonly NumericUpDown _maxClients = new() { Minimum = 1, Maximum = 100000, Width = Theme.S(90) };
    private readonly ComboBox _logLevel = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    private readonly Banner _messages = new();
    private readonly Button _save = new() { Text = "Save...", AutoSize = true };
    private readonly TabControl _tabs = new();
    private bool _filling;
    private string[] _policyValues = RedisSettings.Policies;
    private string[] _logLevelValues = RedisSettings.LogLevels;

    /// <summary>Set when the user confirmed the review: what to write and how.</summary>
    public SavePlan? Plan { get; private set; }

    /// <param name="usedDatabases">The database numbers that hold keys now, or null if Redis couldn't be asked.</param>
    public ConfigEditorForm(RedisServiceInfo service, IReadOnlyList<RedisServiceInfo> allServices, HashSet<int> listeningPorts, List<int>? usedDatabases)
    {
        _usedDatabases = usedDatabases;
        _service = service;
        _otherServices = allServices.Where(s => !s.Name.Equals(service.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        _listeningPorts = listeningPorts;
        _originalBytes = File.ReadAllBytes(service.ConfigFile!);
        _file = RedisConfigFile.Parse(_originalBytes);
        _original = RedisSettings.Read(_file);
        _portMode = !service.PortOnCommandLine ? PortMode.InConfig
            : service.Kind == ServiceKind.RedisService ? PortMode.OnCommandLine
            : PortMode.Fixed;

        Text = $"Redis settings: {service.Name}";
        Font = Theme.UiFont;
        Icon = Theme.AppIcon;
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None; // sizes are scaled with Theme.S
        ClientSize = new Size(Theme.S(720), Theme.S(640));
        MinimumSize = new Size(Theme.S(620), Theme.S(560));

        BuildLayout();
        Fill(_original);
        HookEvents();
        Check(out _);
    }

    private static Label Help(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Theme.MutedText,
        UseMnemonic = false,
        Margin = new Padding(Theme.S(3), 0, Theme.S(3), Theme.S(10))
    };

    #region Layout

    /// <summary>A tab page with a grid: caption | input, help text under the input.</summary>
    private sealed class Page
    {
        public TabPage Tab { get; }
        private readonly TableLayoutPanel _grid;
        private int _row;
        private readonly List<Label> _wrapping = [];

        public Page(string title)
        {
            Tab = new TabPage(title) { BackColor = Color.White, Padding = Padding.Empty };
            _grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                AutoScroll = true,
                Padding = new Padding(Theme.S(14), Theme.S(12), Theme.S(14), Theme.S(8)),
                BackColor = Color.White
            };
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Tab.Controls.Add(_grid);
            _grid.Resize += (_, _) => Rewrap();
        }

        private void Rewrap()
        {
            var width = Math.Max(Theme.S(200), _grid.ClientSize.Width - _grid.Padding.Horizontal - Theme.S(170));
            var full = Math.Max(Theme.S(200), _grid.ClientSize.Width - _grid.Padding.Horizontal - Theme.S(12));
            foreach (var label in _wrapping)
            {
                var max = _grid.GetColumnSpan(label) > 1 ? full : width;
                if (label.MaximumSize.Width != max)
                    label.MaximumSize = new Size(max, 0);
            }
            foreach (var banner in _grid.Controls.OfType<Banner>())
                banner.Rewrap();
        }

        /// <summary>A section heading across both columns.</summary>
        public void Heading(string text)
        {
            _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var label = new Label
            {
                Text = text,
                AutoSize = true,
                Font = Theme.BoldFont,
                UseMnemonic = false,
                Margin = new Padding(Theme.S(3), _row == 0 ? 0 : Theme.S(8), Theme.S(3), Theme.S(6))
            };
            _grid.Controls.Add(label, 0, _row);
            _grid.SetColumnSpan(label, 2);
            _row++;
        }

        /// <summary>A caption and an input on one row.</summary>
        public void Field(string caption, Control input)
        {
            _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _grid.Controls.Add(new Label
            {
                Text = caption,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                UseMnemonic = false,
                Margin = new Padding(Theme.S(3), Theme.S(4), Theme.S(14), Theme.S(4))
            }, 0, _row);
            input.Margin = new Padding(Theme.S(3), Theme.S(3), Theme.S(3), Theme.S(3));
            if (input.Dock == DockStyle.None)
                input.Anchor = AnchorStyles.Left;
            _grid.Controls.Add(input, 1, _row);
            _row++;
        }

        /// <summary>A control across both columns (radio buttons, check boxes, banners).</summary>
        public void Full(Control control, int indent = 0)
        {
            _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            control.Margin = new Padding(Theme.S(3 + indent), control.Margin.Top, Theme.S(3), control.Margin.Bottom);
            _grid.Controls.Add(control, 0, _row);
            _grid.SetColumnSpan(control, 2);
            if (control is Label label)
                _wrapping.Add(label);
            _row++;
        }

        /// <summary>Grey help text: under an input (column 2), or across the page with an indent.</summary>
        public void HelpText(Label label, bool underInput = true, int indent = 0)
        {
            _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (underInput)
            {
                _grid.Controls.Add(label, 1, _row);
            }
            else
            {
                label.Margin = new Padding(Theme.S(3 + indent), 0, Theme.S(3), Theme.S(10));
                _grid.Controls.Add(label, 0, _row);
                _grid.SetColumnSpan(label, 2);
            }
            _wrapping.Add(label);
            _row++;
        }

        public void HelpText(string text, bool underInput = true, int indent = 0) => HelpText(Help(text), underInput, indent);

        public void End()
        {
            _grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _grid.Controls.Add(new Panel { Height = 1, Margin = Padding.Empty }, 0, _row);
            _row++;
            _grid.RowCount = _row;
        }
    }

    private void BuildLayout()
    {
        Padding = new Padding(Theme.S(14), Theme.S(12), Theme.S(14), Theme.S(12));

        // Which service and file this is.
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var title = new Label { Text = _service.Name, AutoSize = true, Font = new Font(Theme.UiFont.FontFamily, 12f), UseMnemonic = false, Margin = new Padding(Theme.S(3), 0, Theme.S(3), Theme.S(2)) };
        var fileLine = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, Theme.S(10)) };
        fileLine.Controls.Add(new Label
        {
            Text = $"{_service.StatusText}  ·  Config file {_service.ConfigFile}",
            AutoSize = true,
            ForeColor = Theme.MutedText,
            UseMnemonic = false,
            Margin = new Padding(Theme.S(3), Theme.S(2), Theme.S(6), 0)
        });
        var notepad = new LinkLabel { Text = "Open in Notepad", AutoSize = true, Margin = new Padding(0, Theme.S(2), 0, 0) };
        notepad.LinkClicked += (_, _) => OpenInNotepad(_service.ConfigFile!);
        fileLine.Controls.Add(notepad);
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.Controls.Add(title, 0, 0);
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.Controls.Add(fileLine, 0, 1);
        header.RowCount = 2;

        _tabs.Dock = DockStyle.Fill;
        _tabs.Padding = new Point(Theme.S(12), Theme.S(4));
        _tabs.TabPages.Add(BuildConnections());
        _tabs.TabPages.Add(BuildPassword());
        _tabs.TabPages.Add(BuildMemory());
        _tabs.TabPages.Add(BuildSaving());
        _tabs.TabPages.Add(BuildGeneral());

        // Messages and buttons at the bottom.
        var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _messages.Margin = new Padding(0, Theme.S(10), 0, 0);
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.Controls.Add(_messages, 0, 0);
        footer.SetColumnSpan(_messages, 2);
        var restore = new Button { Text = "Restore a backup...", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, Theme.S(12), 0, 0) };
        restore.Click += (_, _) => RestoreBackup();
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, WrapContents = false, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0, Theme.S(12), 0, 0) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(Theme.S(88), 0), Margin = new Padding(Theme.S(6), 0, 0, 0) };
        _save.MinimumSize = new Size(Theme.S(88), 0);
        _save.Margin = Padding.Empty;
        _save.Click += (_, _) => OnSave();
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_save);
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.Controls.Add(restore, 0, 1);
        footer.Controls.Add(buttons, 1, 1);
        footer.RowCount = 2;

        // Docking order: the last control added is placed first.
        Controls.Add(_tabs);
        Controls.Add(footer);
        Controls.Add(header);
        AcceptButton = _save;
        CancelButton = cancel;
        footer.Resize += (_, _) => _messages.Rewrap();
    }

    private TabPage BuildConnections()
    {
        var page = new Page("Connections");
        page.Heading("Who can connect to Redis");
        page.Full(_thisPc);
        page.HelpText("Only programs on this PC, such as a website on this server, can connect.", underInput: false, indent: 20);
        page.Full(_network);
        page.HelpText("Redis also listens on the addresses ticked below, so other computers can reach it. Needs a password, and Windows Firewall must allow the port; Redis Manager does not change the firewall.", underInput: false, indent: 20);
        _addresses.Height = Theme.S(86);
        _addresses.Dock = DockStyle.Fill;
        _addresses.Margin = new Padding(Theme.S(23), 0, Theme.S(3), Theme.S(10));
        page.Full(_addresses, indent: 20);
        _addresses.Margin = new Padding(Theme.S(23), 0, Theme.S(3), Theme.S(10));
        if (_original.Access == NetworkAccess.Custom)
        {
            _customBind.Text = RedisSettings.DescribeAccess(_original) + "  (kept as it is)";
            page.Full(_customBind);
            page.HelpText("redis.conf has a setting this window doesn't offer. It stays as it is unless you choose one of the options above.", underInput: false, indent: 20);
        }

        page.Heading("Port and idle connections");
        page.Field("Port", _port);
        page.HelpText(_portMode switch
        {
            PortMode.OnCommandLine => "Set on the service's command line (--port), which wins over redis.conf; saving changes it there. The website's REDIS_PORT must match.",
            PortMode.Fixed => $"Set on the command line of the {_service.KindText} service, so it can't be changed here.",
            _ => "The website's REDIS_PORT must match. Each Redis service needs its own port."
        });
        _port.Enabled = _portMode != PortMode.Fixed;
        page.Field("Close idle connections after", WithUnit(_timeout, "seconds"));
        page.HelpText("0 = never (Redis's default). PHP and Laravel open a connection per request, so 0 is fine for websites.");
        page.End();
        return page.Tab;
    }

    private static Control WithUnit(Control input, string unit)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        input.Margin = new Padding(0, 0, Theme.S(6), 0);
        flow.Controls.Add(input);
        flow.Controls.Add(new Label { Text = unit, AutoSize = true, Margin = new Padding(0, Theme.S(4), 0, 0) });
        return flow;
    }

    private TabPage BuildPassword()
    {
        var page = new Page("Password");
        page.Heading("Password");
        if (_original.UsesAcl)
        {
            page.Full(new Banner("This redis.conf defines Redis users (\"user\" or \"aclfile\" lines). Their passwords are managed there, so this page is switched off. Use Open in Notepad to change them.", Banner.Style.Info));
            _usePassword.Enabled = _password.Enabled = _confirm.Enabled = _showPassword.Enabled = _generate.Enabled = _copyPassword.Enabled = false;
        }
        page.Full(_usePassword);
        page.HelpText("Every program that connects must send this password first (Redis's requirepass).", underInput: false, indent: 20);
        _password.Dock = DockStyle.Fill;
        _confirm.Dock = DockStyle.Fill;
        page.Field("Password", _password);
        page.Field("Type it again", _confirm);
        var tools = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        _showPassword.Margin = new Padding(0, Theme.S(4), Theme.S(12), 0);
        tools.Controls.Add(_showPassword);
        tools.Controls.Add(_generate);
        tools.Controls.Add(_copyPassword);
        page.Field("", tools);
        page.HelpText($"At least {RedisSettings.MinPasswordLength} characters: letters, digits and {string.Join(" ", RedisSettings.PasswordSymbols.ToCharArray())} (these need no quotes in redis.conf or in the website's .env file).");
        page.Full(new Banner("When you change the password, change REDIS_PASSWORD in the website's .env file at the same time. Until both match, the website can't use Redis (no cache, no sessions).", Banner.Style.Warning) { Margin = new Padding(0, Theme.S(6), 0, 0) });
        page.End();
        return page.Tab;
    }

    private TabPage BuildMemory()
    {
        var page = new Page("Memory");
        page.Heading("Memory limit");
        page.Full(_limitMemory);
        foreach (var unit in new[] { "MB", "GB" })
            _memoryUnit.Items.Add(unit);
        var amount = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _memory.Margin = new Padding(0, 0, Theme.S(6), 0);
        amount.Controls.Add(_memory);
        amount.Controls.Add(_memoryUnit);
        page.Field("At most", amount);
        page.HelpText(_memoryInfo);

        page.Heading("When the limit is reached");
        _policy.Dock = DockStyle.Fill;
        page.Field("Redis should", _policy);
        page.HelpText(_policyHelp);
        page.End();
        return page.Tab;
    }

    private TabPage BuildSaving()
    {
        var page = new Page("Saving data");
        page.Heading("What Redis keeps on disk");
        page.Full(_saveNone);
        page.HelpText("Fastest. Redis starts empty after every restart: cached data is simply built again, but everyone stored in sessions is logged out.", underInput: false, indent: 20);
        page.Full(_saveSnapshots);
        page.HelpText(_snapshotHelp, underInput: false, indent: 20);
        page.Full(_saveBoth);
        page.HelpText("Redis also writes every change to a log file (appendonly), so a crash loses at most about one second of changes. Uses more disk space and disk writes.", underInput: false, indent: 20);
        if (_original.Persistence == Persistence.LogOnly)
            page.Full(_saveCustom);

        page.Full(new Banner(
            "Windows: each snapshot copies all of Redis's data in memory, and Redis pauses while it does: about 0.4 s per GB of data with this build. " +
            "Keep enough free memory for a second copy of the data. A stop or restart also saves, so it takes longer with more data.", Banner.Style.Info)
        { Margin = new Padding(0, Theme.S(6), 0, Theme.S(10)) });

        var dataFolder = new TextBox
        {
            Text = _service.DataFolder ?? "unknown",
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = Color.White,
            Dock = DockStyle.Fill,
            TabStop = false
        };
        page.Field("Data folder", dataFolder);
        page.HelpText(_service.DirOnCommandLine
            ? "Set when the service was added. To use another folder, remove the service and add it again (the service account needs access to the new folder)."
            : "Set by \"dir\" in redis.conf.");
        page.End();
        return page.Tab;
    }

    private TabPage BuildGeneral()
    {
        var page = new Page("General");
        page.Heading("Databases");
        page.Field("Number of databases", _databases);
        page.HelpText(_databasesHelp);

        page.Heading("Connections at the same time");
        page.Field("At most", WithUnit(_maxClients, "clients"));
        page.HelpText($"This Windows build serves about 2,040 connections at once, so the limit here is {RedisSettings.MaxClientsLimit:N0}. A website usually needs far fewer.");

        page.Heading("Log");
        _logLevel.Width = Theme.S(320);
        page.Field("Detail", _logLevel);
        if (_service.LogLevelOnCommandLine != null)
        {
            _logLevel.Enabled = false;
            page.HelpText($"Set on the service's command line (--loglevel {_service.LogLevelOnCommandLine}), which wins over redis.conf.");
        }
        else
        {
            page.HelpText("\"Normal\" shows starts, stops, saves and problems. More detail makes the log grow fast.");
        }

        var where = !string.IsNullOrEmpty(_original.LogFile)
            ? _service.RedisLogFile ?? _original.LogFile
            : _service.LogFolder != null
                ? _service.LogFolder.TrimEnd('\\') + "\\" + LogName() + ".out.log"
                : "the service's output (no log folder set)";
        var whereBox = new TextBox { Text = where, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Color.White, Dock = DockStyle.Fill, TabStop = false };
        page.Field("Written to", whereBox);
        page.End();
        return page.Tab;
    }

    /// <summary>The base name of the service's log files: RedisService --log-name (default: the service name), WinSW: the wrapper's exe name.</summary>
    private string LogName()
    {
        if (_service.Kind == ServiceKind.WinSW && _service.ExePath != null)
            return Path.GetFileNameWithoutExtension(_service.ExePath);
        var match = System.Text.RegularExpressions.Regex.Match(_service.ImagePath, @"--log-name\s+(?:""([^""]*)""|(\S+))");
        return match.Success ? match.Groups[1].Success && match.Groups[1].Length > 0 ? match.Groups[1].Value : match.Groups[2].Value : _service.Name;
    }

    #endregion

    #region Values

    private sealed class AddressItem(string address, string text)
    {
        public string Address { get; } = address;
        public override string ToString() => text;
    }

    private const string AllAddressesItem = "*";

    /// <summary>The IPv4 addresses of this PC's network adapters that are up.</summary>
    private static List<AddressItem> LocalAddresses()
    {
        var list = new List<AddressItem>();
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;
                foreach (var address in adapter.GetIPProperties().UnicastAddresses)
                {
                    if (address.Address.AddressFamily == AddressFamily.InterNetwork)
                        list.Add(new AddressItem(address.Address.ToString(), $"{address.Address}   ({adapter.Name})"));
                }
            }
        }
        catch (Exception)
        {
            // Then only "all addresses" is offered.
        }
        return list;
    }

    private void Fill(RedisSettings s)
    {
        _filling = true;
        try
        {
            _addresses.Items.Clear();
            _addresses.Items.Add(new AddressItem(AllAddressesItem, "All addresses of this PC, also ones added later"));
            var local = LocalAddresses();
            foreach (var item in local)
                _addresses.Items.Add(item);
            // Addresses in redis.conf this PC doesn't have (any more) stay listed.
            foreach (var address in s.ChosenAddresses.Where(a => local.All(l => l.Address != a)))
                _addresses.Items.Add(new AddressItem(address, $"{address}   (not found on this PC now)"));
            for (var i = 0; i < _addresses.Items.Count; i++)
            {
                var address = ((AddressItem)_addresses.Items[i]).Address;
                _addresses.SetItemChecked(i, s.Access == NetworkAccess.AllAddresses ? address == AllAddressesItem
                    : s.Access == NetworkAccess.ChosenAddresses && s.ChosenAddresses.Contains(address));
            }
            _thisPc.Checked = s.Access == NetworkAccess.ThisPcOnly;
            _network.Checked = s.Access is NetworkAccess.AllAddresses or NetworkAccess.ChosenAddresses;
            _customBind.Checked = s.Access == NetworkAccess.Custom;

            _port.Value = Clamp(_service.PortOnCommandLine ? _service.Port ?? s.Port : s.Port, _port);
            _timeout.Value = Clamp(s.IdleTimeoutSeconds, _timeout);

            _usePassword.Checked = s.Password != null;
            _password.Text = s.Password ?? "";
            _confirm.Text = s.Password ?? "";

            _limitMemory.Checked = s.MaxMemoryBytes > 0;
            if (s.MaxMemoryBytes > 0 && s.MaxMemoryBytes % (1L << 30) == 0)
            {
                _memoryUnit.SelectedIndex = 1;
                _memory.Value = Clamp(s.MaxMemoryBytes >> 30, _memory);
            }
            else
            {
                _memoryUnit.SelectedIndex = 0;
                _memory.Value = Clamp(s.MaxMemoryBytes > 0 ? (s.MaxMemoryBytes + (1L << 20) - 1) >> 20 : DefaultLimitMb(), _memory);
            }

            if (!_policyValues.Contains(s.Policy))
                _policyValues = [.. _policyValues, s.Policy];
            _policy.Items.Clear();
            foreach (var policy in _policyValues)
                _policy.Items.Add(RedisSettings.DescribePolicy(policy));
            _policy.SelectedIndex = Array.IndexOf(_policyValues, s.Policy);

            _saveNone.Checked = s.Persistence == Persistence.None;
            _saveSnapshots.Checked = s.Persistence == Persistence.Snapshots;
            _saveBoth.Checked = s.Persistence == Persistence.SnapshotsAndLog;
            _saveCustom.Checked = s.Persistence == Persistence.LogOnly;

            _databases.Value = Clamp(s.Databases, _databases);
            _maxClients.Value = Clamp(s.MaxClients, _maxClients);
            if (!_logLevelValues.Contains(s.LogLevel))
                _logLevelValues = [.. _logLevelValues, s.LogLevel];
            _logLevel.Items.Clear();
            foreach (var level in _logLevelValues)
                _logLevel.Items.Add(RedisSettings.DescribeLogLevel(level));
            _logLevel.SelectedIndex = Array.IndexOf(_logLevelValues, s.LogLevel);
        }
        finally
        {
            _filling = false;
        }
    }

    private static decimal Clamp(long value, NumericUpDown box) => Math.Max(box.Minimum, Math.Min(box.Maximum, value));

    /// <summary>A starting value when someone ticks "Limit": a quarter of the PC's memory, at least 256 MB.</summary>
    private long DefaultLimitMb() => _totalMemory > 0 ? Math.Max(256, (_totalMemory >> 20) / 4 / 256 * 256) : 1024;

    /// <summary>The settings as shown in the window.</summary>
    private RedisSettings Current()
    {
        var s = _original.Clone();
        if (_thisPc.Checked)
        {
            s.Access = NetworkAccess.ThisPcOnly;
        }
        else if (_network.Checked)
        {
            var chosen = _addresses.CheckedItems.Cast<AddressItem>().Select(a => a.Address).ToList();
            s.Access = chosen.Contains(AllAddressesItem) ? NetworkAccess.AllAddresses : NetworkAccess.ChosenAddresses;
            s.ChosenAddresses = chosen.Where(a => a != AllAddressesItem).ToList();
        }
        else
        {
            s.Access = NetworkAccess.Custom;
            s.ChosenAddresses = [.. _original.ChosenAddresses];
        }

        s.Port = (int)_port.Value;
        s.IdleTimeoutSeconds = (int)_timeout.Value;
        if (!_original.UsesAcl)
            s.Password = _usePassword.Checked ? _password.Text : null;

        s.MaxMemoryBytes = _limitMemory.Checked ? (long)_memory.Value << (_memoryUnit.SelectedIndex == 1 ? 30 : 20) : 0;
        s.Policy = _policyValues[Math.Max(0, _policy.SelectedIndex)];
        s.Persistence = _saveNone.Checked ? Persistence.None
            : _saveSnapshots.Checked ? Persistence.Snapshots
            : _saveBoth.Checked ? Persistence.SnapshotsAndLog
            : Persistence.LogOnly;
        // Turning snapshots on after "don't save" uses Redis's default schedule.
        if (s.Persistence is Persistence.Snapshots or Persistence.SnapshotsAndLog && s.SaveRules.Count == 0)
            s.SaveRules = [.. RedisSettings.DefaultSaveRules];
        if (s.Persistence == Persistence.None)
            s.SaveRules = [];
        if (s.Persistence == Persistence.LogOnly)
            s.SaveRules = [.. _original.SaveRules];

        s.Databases = (int)_databases.Value;
        s.MaxClients = (int)_maxClients.Value;
        s.LogLevel = _logLevelValues[Math.Max(0, _logLevel.SelectedIndex)];
        return s;
    }

    #endregion

    #region Checks

    private void HookEvents()
    {
        foreach (var radio in new[] { _thisPc, _network, _customBind, _saveNone, _saveSnapshots, _saveBoth, _saveCustom })
            radio.CheckedChanged += (_, _) => Changed();
        _addresses.ItemCheck += (_, e) =>
        {
            if (_filling)
                return;
            // Ticking an address means "network": select it for the user.
            if (e.NewValue == CheckState.Checked && !_network.Checked)
                _network.Checked = true;
            // CheckedItems changes only after this event.
            if (IsHandleCreated)
                BeginInvoke(new Action(Changed));
        };
        foreach (var box in new[] { _port, _timeout, _memory, _databases, _maxClients })
        {
            box.ValueChanged += (_, _) => Changed();
            box.TextChanged += (_, _) => Changed();
        }
        foreach (var check in new[] { _usePassword, _limitMemory })
            check.CheckedChanged += (_, _) => Changed();
        _password.TextChanged += (_, _) => Changed();
        _confirm.TextChanged += (_, _) => Changed();
        foreach (var combo in new[] { _memoryUnit, _policy, _logLevel })
            combo.SelectedIndexChanged += (_, _) => Changed();
        _memoryUnit.SelectedIndexChanged += (_, _) =>
        {
            if (_filling)
                return;
            // Keep the amount: 2 GB <-> 2048 MB.
            _filling = true;
            try
            {
                _memory.Value = _memoryUnit.SelectedIndex == 1
                    ? Clamp(Math.Max(1, (long)Math.Round(_memory.Value / 1024m)), _memory)
                    : Clamp((long)_memory.Value * 1024, _memory);
            }
            finally
            {
                _filling = false;
            }
            Changed();
        };
        _showPassword.CheckedChanged += (_, _) =>
        {
            _password.UseSystemPasswordChar = !_showPassword.Checked;
            _confirm.UseSystemPasswordChar = !_showPassword.Checked;
        };
        _generate.Click += (_, _) =>
        {
            var password = RedisSettings.GeneratePassword();
            _usePassword.Checked = true;
            _password.Text = password;
            _confirm.Text = password;
            _showPassword.Checked = true;
        };
        _copyPassword.Click += (_, _) =>
        {
            if (_password.Text.Length > 0)
                ResultDialog.CopyToClipboard(_password.Text);
        };
    }

    private void Changed()
    {
        if (_filling)
            return;
        Check(out _);
    }

    /// <summary>Checks everything, shows the result, enables Save.</summary>
    private bool Check(out RedisSettings settings)
    {
        var s = Current();
        settings = s;
        var errors = new List<string>();
        var warnings = new List<string>();

        // Enable what belongs to the current choices.
        _addresses.Enabled = true;
        var passwordOn = _usePassword.Checked && !_original.UsesAcl;
        _password.Enabled = _confirm.Enabled = _showPassword.Enabled = _copyPassword.Enabled = passwordOn;
        _memory.Enabled = _memoryUnit.Enabled = _limitMemory.Checked;
        _policy.Enabled = true;

        // Connections
        if (_network.Checked && _addresses.CheckedItems.Count == 0)
            errors.Add("Connections: tick at least one address that other computers should use, or choose \"This PC only\".");
        if (s.ReachableFromNetwork && s.Password == null && !s.UsesAcl)
            errors.Add("Connections: Redis can be reached from the network, so it needs a password. Set one on the Password tab.");
        if (s.ReachableFromNetwork && s.Access != _original.Access)
            warnings.Add($"Other computers can connect once Windows Firewall allows port {s.Port}; Redis Manager doesn't change the firewall.");
        var port = (int)_port.Value;
        var portChanged = port != CurrentPort;
        if (portChanged)
        {
            var owner = _otherServices.FirstOrDefault(o => o.Port == port);
            if (owner != null)
                errors.Add($"Port {port} is already used by the Redis service \"{owner.Name}\".");
            else if (_listeningPorts.Contains(port))
                warnings.Add($"Something on this PC already listens on port {port}; Redis can't start while it does.");
            warnings.Add($"Change REDIS_PORT to {port} in the website's .env file too.");
        }

        // Password
        if (passwordOn)
        {
            var changed = s.Password != _original.Password;
            if (_password.Text.Length == 0)
                errors.Add("Password: enter a password, or untick \"Require a password\".");
            else if (changed && RedisSettings.CheckPassword(_password.Text) is { } problem)
                errors.Add("Password: " + problem);
            else if (_password.Text != _confirm.Text)
                errors.Add("Password: the two passwords are not the same.");
            else if (!changed && RedisSettings.CheckPassword(_password.Text) != null)
                warnings.Add($"The current password is weak (shorter than {RedisSettings.MinPasswordLength} characters or unusual characters). Consider generating a new one.");
            if (changed && errors.Count == 0)
                warnings.Add("Change REDIS_PASSWORD in the website's .env file to the new password at the same time.");
        }
        else if (!_original.UsesAcl && _original.Password != null)
        {
            warnings.Add("Redis will accept connections without a password.");
        }

        // Memory
        var others = _otherServices.Select(o => new KeyValuePair<string, long>(o.Name, OtherLimit(o))).ToList();
        _memoryInfo.Text = MemoryInfoText(others);
        if (_limitMemory.Checked)
        {
            if (s.MaxMemoryBytes < (long)RedisSettings.MinMemoryMb << 20)
                errors.Add($"Memory: the limit must be at least {RedisSettings.MinMemoryMb} MB.");
            else if (_totalMemory > 0 && s.MaxMemoryBytes > _totalMemory)
                errors.Add($"Memory: the limit is more than this PC has ({RedisSettings.DescribeMemory(_totalMemory)}).");
            else if (_totalMemory > 0)
            {
                var total = s.MaxMemoryBytes + others.Where(o => o.Value > 0).Sum(o => o.Value);
                if (total > _totalMemory * 3 / 4)
                    warnings.Add($"All Redis services together may use {RedisSettings.DescribeMemory(total)}, more than 3/4 of this PC's {RedisSettings.DescribeMemory(_totalMemory)}. Windows and the website need memory too.");
                if (s.Persistence != Persistence.None && s.MaxMemoryBytes * 2 > _totalMemory * 9 / 10)
                    warnings.Add("Each snapshot needs a second copy of the data in memory on Windows. With this limit, a snapshot may fail when Redis is full.");
            }
        }
        else
        {
            warnings.Add("No memory limit: Redis may use all the memory of this PC. A limit is recommended.");
        }
        _policyHelp.Text = PolicyHelp(s.Policy, _limitMemory.Checked);

        // Saving data
        _snapshotHelp.Text = "Redis writes all its data to dump.rdb from time to time: " +
                             RedisSettings.DescribeSaveRules(s.SaveRules.Count > 0 ? s.SaveRules : [.. RedisSettings.DefaultSaveRules]) +
                             ". After a crash, the changes since the last snapshot are lost.";
        if (s.Persistence == Persistence.None && _original.Persistence != Persistence.None)
            warnings.Add("Redis will not save any data: after every restart it starts empty, and users are logged out if sessions are stored in it.");

        // General
        _databasesHelp.Text = DatabasesHelp(s.Databases);
        var highestUsed = _usedDatabases is { Count: > 0 } ? _usedDatabases.Max() : -1;
        if (highestUsed >= s.Databases)
            errors.Add($"Databases: database {highestUsed} holds data now, so Redis needs at least {highestUsed + 1}. With fewer, Redis would refuse to start, because its saved data uses that number.");
        else if (s.Databases < _original.Databases && _usedDatabases == null)
            warnings.Add($"Redis isn't answering now, so Redis Manager can't check which databases hold data. If saved data uses database {s.Databases} or higher, Redis won't start, and the previous settings are put back.");
        if (s.Databases < _original.Databases && errors.Count == 0)
            warnings.Add($"Apps must only use databases 0 to {s.Databases - 1} (in Laravel: REDIS_DB and REDIS_CACHE_DB in .env). A higher number gives them an error.");
        if (s.MaxClients > RedisSettings.MaxClientsLimit)
            errors.Add($"Clients: at most {RedisSettings.MaxClientsLimit:N0} on Windows (this build serves about 2,040 connections at once).");

        if (_original.Includes.Count > 0)
            warnings.Add($"redis.conf includes other files ({string.Join(", ", _original.Includes)}); settings in them may override the ones here.");

        var changes = Changes(_original, s);
        if (errors.Count > 0)
            _messages.SetMessage(string.Join("\r\n", errors.Concat(warnings)), Banner.Style.Error);
        else if (warnings.Count > 0)
            _messages.SetMessage(string.Join("\r\n", warnings), Banner.Style.Warning);
        else
            _messages.SetMessage(changes.Count == 0 ? "No changes yet." : $"{changes.Count} change{(changes.Count == 1 ? "" : "s")}. Click Save... to review {(changes.Count == 1 ? "it" : "them")}.",
                changes.Count == 0 ? Banner.Style.Info : Banner.Style.Success);

        _save.Enabled = errors.Count == 0 && changes.Count > 0;
        return errors.Count == 0;
    }

    /// <summary>The port Redis listens on now (command line or redis.conf).</summary>
    private int CurrentPort => _service.PortOnCommandLine && _service.Port is int p ? p : _original.Port;

    private string MemoryInfoText(List<KeyValuePair<string, long>> others)
    {
        var text = _totalMemory > 0 ? $"This PC has {RedisSettings.DescribeMemory(_totalMemory)} of memory." : "";
        if (others.Count > 0)
            text += (text.Length > 0 ? " " : "") + "Other Redis services: " +
                    string.Join(", ", others.Select(o => $"{o.Key} {(o.Value > 0 ? RedisSettings.DescribeMemory(o.Value) : o.Value == 0 ? "no limit" : "unknown")}")) + ".";
        return text + (text.Length > 0 ? " " : "") + "Redis needs some memory beyond its data, too.";
    }

    /// <summary>Another service's memory limit in bytes: 0 = none, -1 = unknown.</summary>
    private static long OtherLimit(RedisServiceInfo service)
    {
        try
        {
            if (service.ConfigFile == null || !File.Exists(service.ConfigFile))
                return -1;
            return RedisSettings.Read(RedisConfigFile.Load(service.ConfigFile)).MaxMemoryBytes;
        }
        catch (Exception)
        {
            return -1;
        }
    }

    private static string PolicyHelp(string policy, bool limited)
    {
        var text = policy switch
        {
            "noeviction" => "Nothing is removed. When Redis is full, writes fail with an error (\"OOM command not allowed\"). For data that must never disappear.",
            "allkeys-lru" => "Recommended for a cache: Redis makes room by removing the keys nobody read or wrote for the longest time.",
            "allkeys-lfu" => "Makes room by removing the keys used least often; keys used a lot stay, even if not used in the last minutes.",
            "allkeys-lrm" => "Makes room by removing the keys that were not changed for the longest time, even if they are read often.",
            "allkeys-random" => "Makes room by removing any keys at random.",
            "volatile-ttl" => "Only keys with an expiry time can be removed, the ones that expire soonest first. Keys without one are kept; when only those are left, writes fail.",
            _ when policy.StartsWith("volatile-", StringComparison.Ordinal) =>
                "Only keys with an expiry time (for example cache entries and sessions with a lifetime) can be removed; keys without one are kept. When only those are left, writes fail.",
            _ => ""
        };
        return limited ? text : "Applies only with a memory limit. " + text;
    }

    /// <summary>The list for the review: what changes, from what to what.</summary>
    private List<SettingChange> Changes(RedisSettings before, RedisSettings after)
    {
        var list = new List<SettingChange>();
        void Add(string setting, string a, string b, bool stopFirst = false)
        {
            if (a != b)
                list.Add(new SettingChange(setting, a, b, stopFirst));
        }
        Add("Who can connect", RedisSettings.DescribeAccess(before), RedisSettings.DescribeAccess(after), stopFirst: true);
        if (_portMode != PortMode.Fixed)
            Add("Port", CurrentPort.ToString(CultureInfo.InvariantCulture), after.Port.ToString(CultureInfo.InvariantCulture), stopFirst: true);
        Add("Close idle connections after", DescribeTimeout(before.IdleTimeoutSeconds), DescribeTimeout(after.IdleTimeoutSeconds));
        if (!before.UsesAcl && before.Password != after.Password)
            list.Add(new SettingChange("Password", before.Password == null ? "none" : "set", after.Password == null ? "none" : before.Password == null ? "set" : "changed", true));
        Add("Memory limit", RedisSettings.DescribeMemory(before.MaxMemoryBytes), RedisSettings.DescribeMemory(after.MaxMemoryBytes));
        Add("When the limit is reached", RedisSettings.DescribePolicy(before.Policy), RedisSettings.DescribePolicy(after.Policy));
        Add("Saving data", RedisSettings.DescribePersistence(before), RedisSettings.DescribePersistence(after));
        Add("Number of databases", before.Databases.ToString(CultureInfo.InvariantCulture), after.Databases.ToString(CultureInfo.InvariantCulture));
        Add("Clients at most", before.MaxClients.ToString("N0", CultureInfo.InvariantCulture), after.MaxClients.ToString("N0", CultureInfo.InvariantCulture));
        Add("Log detail", RedisSettings.DescribeLogLevel(before.LogLevel), RedisSettings.DescribeLogLevel(after.LogLevel));
        return list;
    }

    private string DatabasesHelp(int count)
    {
        var text = $"Redis keeps separate numbered databases, 0 to {count - 1}; programs choose one by its number (in Laravel: REDIS_DB, default 0, and REDIS_CACHE_DB, default 1). Redis's default is 16. Changes apply after a restart.";
        if (_usedDatabases == null)
            return text + " Redis isn't answering now, so which databases hold data is unknown.";
        if (_usedDatabases.Count == 0)
            return text + " No database holds data right now.";
        var list = _usedDatabases.Select(d => d.ToString(CultureInfo.InvariantCulture)).ToList();
        var names = list.Count == 1 ? list[0] : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[list.Count - 1];
        return text + $" Holding data now: database{(list.Count == 1 ? "" : "s")} {names}.";
    }

    private static string DescribeTimeout(int seconds) => seconds == 0 ? "never" : $"{seconds} s";

    #endregion

    #region Save and restore

    private void OnSave()
    {
        if (!Check(out var settings))
            return;
        var changes = Changes(_original, settings);
        if (changes.Count == 0)
            return;

        var file = _file.Clone();
        settings.WriteChanges(_original, file, writePort: _portMode == PortMode.InConfig);
        var plan = new SavePlan
        {
            Service = _service,
            ConfigFile = _service.ConfigFile!,
            OriginalBytes = _originalBytes,
            NewBytes = file.ToBytes(),
            Changes = changes,
            NewCommandLinePort = _portMode == PortMode.OnCommandLine && settings.Port != CurrentPort ? settings.Port : null,
            NewHost = ConnectHost(settings.BindFor()),
            NewPort = _portMode == PortMode.InConfig ? settings.Port : _portMode == PortMode.OnCommandLine ? settings.Port : CurrentPort,
            NewPassword = settings.UsesAcl ? _service.Password : settings.Password
        };
        if (Review(plan))
        {
            Plan = plan;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    private bool Review(SavePlan plan)
    {
        using var review = new ReviewChangesForm(plan);
        return review.ShowDialog(this) == DialogResult.OK;
    }

    /// <summary>The address to check Redis on, from the bind addresses (as RedisService picks it).</summary>
    private static string ConnectHost(List<string> bind)
    {
        var addresses = bind.Select(b => b.TrimStart('-')).Where(a => a.Length > 0).ToList();
        if (addresses.Count == 0 || addresses.Any(a => a is "*" or "0.0.0.0" or "::*" or "::"))
            return "127.0.0.1";
        return addresses.FirstOrDefault(a => a.StartsWith("127.", StringComparison.Ordinal)) ?? addresses[0];
    }

    private void RestoreBackup()
    {
        using var dialog = new BackupListForm(_service.ConfigFile!);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Selected == null)
            return;

        byte[] bytes;
        RedisSettings restored;
        try
        {
            bytes = File.ReadAllBytes(dialog.Selected.Path);
            restored = RedisSettings.Read(RedisConfigFile.Parse(bytes));
        }
        catch (Exception ex)
        {
            ResultDialog.ShowFailure(this, "Restore a backup", ex);
            return;
        }
        if (bytes.SequenceEqual(_originalBytes))
        {
            MessageBox.Show(this, "This backup is the same as the current redis.conf; there is nothing to restore.", "Restore a backup",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // A port on the command line wins over the file: the backup can't change it.
        if (_portMode != PortMode.InConfig)
            restored.Port = CurrentPort;
        var changes = Changes(_original, restored);
        changes.Add(new SettingChange("Whole file", "current redis.conf", $"backup of {dialog.Selected.Time:yyyy-MM-dd HH:mm:ss}",
            needsStopFirst: true));
        var plan = new SavePlan
        {
            Service = _service,
            ConfigFile = _service.ConfigFile!,
            OriginalBytes = _originalBytes,
            NewBytes = bytes,
            Changes = changes,
            NewHost = ConnectHost(restored.BindFor()),
            NewPort = _portMode == PortMode.InConfig ? restored.Port : CurrentPort,
            NewPassword = restored.UsesAcl ? _service.Password : restored.Password,
            RestoredFrom = dialog.Selected.Path
        };
        if (Review(plan))
        {
            Plan = plan;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    private void OpenInNotepad(string path)
    {
        try
        {
            Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), RedisPaths.QuoteArgument(path))?.Dispose();
        }
        catch (Exception ex)
        {
            ResultDialog.ShowFailure(this, "Open in Notepad", ex);
        }
    }

    #endregion
}
