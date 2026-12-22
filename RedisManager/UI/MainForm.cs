using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Security.Principal;
using System.ServiceProcess;
using System.Windows.Forms;
using RedisManager.Services;
using RedisService;
using RedisService.Native;

namespace RedisManager.UI;

/// <summary>
/// The main window: every Redis service on this PC with its status, and the
/// actions for the selected one. All Windows calls run in the background, so
/// the window never freezes; one operation per service at a time.
/// </summary>
internal sealed class MainForm : Form
{
    private const int RefreshIntervalMs = 3000;

    private readonly bool _isAdmin = IsAdministrator();
    private readonly ListView _list = new DoubleBufferedListView();
    private readonly Label _empty = new();
    private readonly ImageList _dots = new();
    private readonly TabControl _tabs = new();
    private readonly TableLayoutPanel _details = new();
    private readonly ListView _events = new DoubleBufferedListView();
    private readonly TextBox _eventText = new();
    private readonly Label _eventsNote = new();
    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripProgressBar _progress = new() { Style = ProgressBarStyle.Marquee, Visible = false, MarqueeAnimationSpeed = 30 };
    private readonly ToolStripStatusLabel _refreshed = new() { ForeColor = Theme.MutedText };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = RefreshIntervalMs };

    private ToolStripButton _startButton = null!, _stopButton = null!, _restartButton = null!, _addButton = null!, _removeButton = null!, _settingsButton = null!, _accessButton = null!;
    private ToolStripDropDownButton _openButton = null!, _startTypeButton = null!;
    private readonly ContextMenuStrip _contextMenu = new();

    private List<RedisServiceInfo> _services = [];
    /// <summary>Service name -> what is being done to it right now.</summary>
    private readonly Dictionary<string, string> _busy = new(StringComparer.OrdinalIgnoreCase);
    private bool _refreshing, _refreshAgain, _closing;

    /// <summary>Permissions rarely change: they are read again after this time, on F5 and after every operation.</summary>
    private static readonly TimeSpan AccessCheckInterval = TimeSpan.FromSeconds(30);
    private readonly ConcurrentDictionary<string, CheckedAccess> _access = new(StringComparer.OrdinalIgnoreCase);
    private readonly TableLayoutPanel _accessBar = new();
    private readonly Banner _accessMessage = new("", Banner.Style.Warning);

    private sealed class CheckedAccess(RedisServiceInfo service)
    {
        public AccessReport? Report { get; } = service.Access;
        public DateTime Time { get; } = DateTime.UtcNow;
        private readonly string _key = KeyOf(service);

        public bool IsCurrent(RedisServiceInfo service) => DateTime.UtcNow - Time < AccessCheckInterval && _key == KeyOf(service);

        // Other settings or a start or stop of the service: check again.
        private static string KeyOf(RedisServiceInfo s) =>
            string.Join("|", s.Account, s.ImagePath, s.ConfigFile, s.DataFolder, s.LogFolder, s.RedisLogFile, s.Status);
    }
    private string? _eventsFor;
    private int _sortColumn;
    private bool _sortDescending;

    public MainForm()
    {
        Text = "Redis Manager";
        Font = Theme.UiFont;
        Icon = Theme.AppIcon;
        BackColor = Theme.WindowBack;
        AutoScaleMode = AutoScaleMode.None; // sizes are scaled with Theme.S
        StartPosition = FormStartPosition.CenterScreen;
        Theme.SetSize(this, 1100, 700, minWidth: 760, minHeight: 480);
        KeyPreview = true;

        var split = BuildBody();
        var toolbar = BuildToolbar();
        var statusStrip = new StatusStrip { Renderer = Theme.Renderer(), SizingGrip = true };
        statusStrip.Items.AddRange([_status, _progress, _refreshed]);
        var header = new HeaderPanel(_isAdmin);

        // Docking order: the last control added is placed first (outermost).
        Controls.Add(split);
        Controls.Add(statusStrip);
        Controls.Add(toolbar);
        Controls.Add(header);

        _timer.Tick += (_, _) => RefreshServices();
        Shown += (_, _) =>
        {
            // Sizes only once the window has its real size: SplitContainer
            // rejects minimums larger than its current height.
            try
            {
                split.Panel1MinSize = Theme.S(100);
                split.Panel2MinSize = Theme.S(120);
                split.SplitterDistance = Math.Max(Theme.S(160), split.Height - Theme.S(290));
            }
            catch (Exception)
            {
                // A very small window: keep the default split.
            }
            RefreshServices();
            _timer.Start();
        };
        SetStatus(_isAdmin ? "Reading the services..." : "Not running as administrator: you can look, but not change anything.");
        UpdateActions();
    }

    #region Layout

    private ToolStrip BuildToolbar()
    {
        var toolbar = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden,
            Renderer = Theme.Renderer(),
            Padding = new Padding(Theme.S(8), Theme.S(4), Theme.S(8), Theme.S(4)),
            ImageScalingSize = new Size(Theme.S(16), Theme.S(16)),
            BackColor = Color.White
        };

        ToolStripButton Button(string text, string glyph, Color color, string tip, Action action)
        {
            var button = new ToolStripButton(text, Theme.Glyph(glyph, color), (_, _) => action())
            {
                DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                ToolTipText = tip,
                Padding = new Padding(Theme.S(4), 0, Theme.S(4), 0)
            };
            return button;
        }

        _startButton = Button("Start", Theme.GlyphStart, Theme.Running, "Start the selected service", StartSelected);
        _stopButton = Button("Stop", Theme.GlyphStop, Theme.Failed, "Stop the selected service; Redis saves its data first, according to redis.conf", StopSelected);
        _restartButton = Button("Restart", Theme.GlyphRestart, Theme.IconColor, "Stop and start the selected service", RestartSelected);
        _addButton = Button("Add...", Theme.GlyphAdd, Theme.IconColor, "Add a new Redis service (Ctrl+N)", AddService);
        _removeButton = Button("Remove...", Theme.GlyphRemove, Theme.IconColor, "Remove the selected service from Windows; keeps its files (Del)", RemoveSelected);

        _settingsButton = Button("Settings...", Theme.GlyphEdit, Theme.IconColor, "Change the selected service's Redis settings: memory, password, saving data... (Ctrl+E)", EditSettings);
        _accessButton = Button("Access...", Theme.GlyphAccess, Theme.IconColor, "Check whether the selected service may use its folders and files, and fix it if not", CheckAccess);

        _openButton = new ToolStripDropDownButton("Open", Theme.Glyph(Theme.GlyphFolder, Theme.IconColor)) { ToolTipText = "Open a file or folder of the selected service" };
        FillOpenMenu(_openButton.DropDownItems);

        _startTypeButton = new ToolStripDropDownButton("Start type", Theme.Glyph(Theme.GlyphSettings, Theme.IconColor)) { ToolTipText = "When Windows starts the selected service" };
        foreach (var mode in new[] { StartMode.Automatic, StartMode.AutomaticDelayed, StartMode.Manual, StartMode.Disabled })
        {
            var item = new ToolStripMenuItem(RedisServiceInfo.StartModeName(mode)) { Tag = mode };
            item.Click += (_, _) => SetStartMode(mode);
            _startTypeButton.DropDownItems.Add(item);
        }
        _startTypeButton.DropDownOpening += (_, _) =>
        {
            var current = Selected?.StartMode;
            foreach (ToolStripMenuItem item in _startTypeButton.DropDownItems)
                item.Checked = current != null && (StartMode)item.Tag == current;
        };

        var refresh = Button("Refresh", Theme.GlyphRefresh, Theme.IconColor, "Read the services again (F5)", RefreshAll);
        refresh.Alignment = ToolStripItemAlignment.Right;
        var about = Button("About", Theme.GlyphInfo, Theme.IconColor, "Version and build details", ShowAbout);
        about.Alignment = ToolStripItemAlignment.Right;

        toolbar.Items.AddRange(
        [
            _startButton, _stopButton, _restartButton, new ToolStripSeparator(),
            _addButton, _removeButton, new ToolStripSeparator(),
            _settingsButton, _accessButton, _openButton, _startTypeButton, about, refresh
        ]);

        // The same actions on right-click.
        _contextMenu.Renderer = Theme.Renderer();
        _contextMenu.Items.Add(MenuItem("Start", Theme.GlyphStart, Theme.Running, StartSelected, _startButton));
        _contextMenu.Items.Add(MenuItem("Stop", Theme.GlyphStop, Theme.Failed, StopSelected, _stopButton));
        _contextMenu.Items.Add(MenuItem("Restart", Theme.GlyphRestart, Theme.IconColor, RestartSelected, _restartButton));
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(MenuItem("Settings...", Theme.GlyphEdit, Theme.IconColor, EditSettings, _settingsButton));
        _contextMenu.Items.Add(MenuItem("Access...", Theme.GlyphAccess, Theme.IconColor, CheckAccess, _accessButton));
        var openMenu = new ToolStripMenuItem("Open", Theme.Glyph(Theme.GlyphFolder, Theme.IconColor));
        FillOpenMenu(openMenu.DropDownItems);
        _contextMenu.Items.Add(openMenu);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(MenuItem("Remove...", Theme.GlyphRemove, Theme.IconColor, RemoveSelected, _removeButton));
        _contextMenu.Opening += (_, e) =>
        {
            UpdateActions();
            e.Cancel = Selected == null;
            openMenu.Enabled = _openButton.Enabled;
        };
        return toolbar;
    }

    private static ToolStripMenuItem MenuItem(string text, string glyph, Color color, Action action, ToolStripItem mirror)
    {
        var item = new ToolStripMenuItem(text, Theme.Glyph(glyph, color), (_, _) => action());
        mirror.EnabledChanged += (_, _) => item.Enabled = mirror.Enabled;
        return item;
    }

    private void FillOpenMenu(ToolStripItemCollection items)
    {
        void Add(string text, Action<RedisServiceInfo> action, Func<RedisServiceInfo, bool> available)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += (_, _) => { if (Selected is { } service) Guard(() => action(service)); };
            item.Tag = available;
            items.Add(item);
        }

        Add("Config file (Notepad)", s => OpenFile(s.ConfigFile, "config file"), s => s.ConfigFile != null);
        Add("Data folder", s => OpenFolder(s.DataFolder, "data folder"), s => s.DataFolder != null);
        Add("Log folder", s => OpenFolder(s.LogFolder, "log folder"), s => s.LogFolder != null);
        Add("Redis log file (Notepad)", s => OpenFile(s.RedisLogFile, "Redis log file"), s => s.RedisLogFile != null);
        Add("Program folder", s => OpenFolder(s.ProgramFolder, "program folder"), s => s.ProgramFolder != null);
        items.Add(new ToolStripSeparator());
        Add("redis-cli (command prompt)", OpenCli, s => s.Port != null && s.ProgramFolder != null);
        items.Add(new ToolStripSeparator());
        var events = new ToolStripMenuItem("Event Viewer: Redis events");
        events.Click += (_, _) => Guard(OpenEventViewer);
        items.Add(events);
        var services = new ToolStripMenuItem("Services console");
        services.Click += (_, _) => Guard(() => Process.Start("services.msc"));
        items.Add(services);

        // Enable each entry by what the selected service has.
        var owner = items.Count > 0 ? items[0].OwnerItem as ToolStripDropDownItem : null;
        if (owner != null)
        {
            owner.DropDownOpening += (_, _) =>
            {
                var service = Selected;
                foreach (ToolStripItem item in owner.DropDownItems)
                {
                    if (item.Tag is Func<RedisServiceInfo, bool> available)
                        item.Enabled = service != null && available(service);
                }
            };
        }
    }

    private SplitContainer BuildBody()
    {
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            BackColor = Theme.WindowBack,
            SplitterWidth = Theme.S(6)
        };
        split.Panel1.Padding = new Padding(Theme.S(10), Theme.S(10), Theme.S(10), 0);
        split.Panel2.Padding = new Padding(Theme.S(10), 0, Theme.S(10), Theme.S(6));

        _dots.ColorDepth = ColorDepth.Depth32Bit;
        _dots.ImageSize = new Size(Theme.S(16), Theme.S(16));
        _dots.Images.Add("running", Theme.Dot(Theme.Running));
        _dots.Images.Add("stopped", Theme.Dot(Theme.Stopped));
        _dots.Images.Add("pending", Theme.Dot(Theme.Pending, hollow: true));
        _dots.Images.Add("failed", Theme.Dot(Theme.Failed));
        _dots.Images.Add("warning", Theme.Dot(Theme.Pending));

        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.MultiSelect = false;
        _list.HideSelection = false;
        _list.GridLines = false;
        _list.BorderStyle = BorderStyle.FixedSingle;
        _list.SmallImageList = _dots;
        _list.Dock = DockStyle.Fill;
        _list.ContextMenuStrip = _contextMenu;
        _list.Columns.Add("Service", Theme.S(150));
        _list.Columns.Add("Status", Theme.S(105));
        _list.Columns.Add("Redis", Theme.S(165));
        _list.Columns.Add("Port", Theme.S(50));
        _list.Columns.Add("Start type", Theme.S(130));
        _list.Columns.Add("Runs as", Theme.S(195));
        _list.Columns.Add("Wrapper", Theme.S(90));
        _list.Columns.Add("Display name", Theme.S(160));
        // The last column takes the space that is left.
        _list.Resize += (_, _) =>
        {
            var others = _list.Columns.Cast<ColumnHeader>().Take(_list.Columns.Count - 1).Sum(c => c.Width);
            _list.Columns[_list.Columns.Count - 1].Width =
                Math.Max(Theme.S(160), _list.Width - others - SystemInformation.VerticalScrollBarWidth - Theme.S(4));
        };
        _list.SelectedIndexChanged += (_, _) =>
        {
            // An error about the service selected before goes with the next refresh.
            if (!_showingServices)
                _statusErrorUntil = DateTime.MinValue;
            UpdateActions();
            ShowDetails();
        };
        _list.DoubleClick += (_, _) => { if (Selected != null) _tabs.SelectedIndex = 0; };
        _list.ColumnClick += (_, e) => SortBy(e.Column);

        _empty.Text = "No Redis services on this PC yet.\r\n\r\nClick Add... to create one.";
        _empty.TextAlign = ContentAlignment.MiddleCenter;
        _empty.Dock = DockStyle.Fill;
        _empty.ForeColor = Theme.MutedText;
        _empty.BackColor = Color.White;
        _empty.Visible = false;
        _empty.Font = new Font(Theme.UiFont.FontFamily, 11f);
        split.Panel1.Controls.Add(_empty);
        split.Panel1.Controls.Add(_list);

        // Details tab: label / value pairs, values selectable for copying.
        _details.Dock = DockStyle.Fill;
        _details.ColumnCount = 2;
        _details.AutoScroll = true;
        _details.BackColor = Color.White;
        _details.Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(12), Theme.S(8));
        _details.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var detailsPage = new TabPage("Details") { BackColor = Color.White };
        detailsPage.Controls.Add(_details);

        // Events tab: recent Windows events for the selected service.
        _events.View = View.Details;
        _events.FullRowSelect = true;
        _events.MultiSelect = false;
        _events.HideSelection = false;
        _events.Dock = DockStyle.Fill;
        _events.BorderStyle = BorderStyle.None;
        _events.SmallImageList = _dots;
        _events.Columns.Add("Time", Theme.S(150));
        _events.Columns.Add("Level", Theme.S(90));
        _events.Columns.Add("Source", Theme.S(170));
        _events.Columns.Add("ID", Theme.S(60));
        _events.Columns.Add("Message", Theme.S(520));
        _events.SelectedIndexChanged += (_, _) =>
            _eventText.Text = _events.SelectedItems.Count > 0 ? ((EventEntry)_events.SelectedItems[0].Tag).Message.Replace("\n", "\r\n").Replace("\r\r", "\r") : "";
        _eventText.Multiline = true;
        _eventText.ReadOnly = true;
        _eventText.ScrollBars = ScrollBars.Vertical;
        _eventText.Dock = DockStyle.Bottom;
        _eventText.Height = Theme.S(70);
        _eventText.BackColor = Theme.WindowBack;
        _eventText.BorderStyle = BorderStyle.None;
        _eventsNote.Dock = DockStyle.Top;
        _eventsNote.AutoSize = false;
        _eventsNote.Height = Theme.S(24);
        _eventsNote.TextAlign = ContentAlignment.MiddleLeft;
        _eventsNote.ForeColor = Theme.MutedText;
        _eventsNote.Padding = new Padding(Theme.S(6), 0, 0, 0);
        _eventsNote.Text = "\"Redis\": from all Redis services on this PC. \"Service Control Manager\": Windows' own events for this service.";
        var eventsPage = new TabPage("Recent events") { BackColor = Color.White };
        eventsPage.Controls.Add(_events);
        eventsPage.Controls.Add(_eventText);
        eventsPage.Controls.Add(_eventsNote);
        // In a small window, the list needs the space more than the text below it.
        eventsPage.Resize += (_, _) => _eventText.Height = Math.Min(Theme.S(70), Math.Max(Theme.S(20), eventsPage.ClientSize.Height / 3));

        _tabs.Dock = DockStyle.Fill;
        _tabs.TabPages.Add(detailsPage);
        _tabs.TabPages.Add(eventsPage);
        _tabs.Padding = new Point(Theme.S(12), Theme.S(4));
        _tabs.SelectedIndexChanged += (_, _) => LoadEventsIfShown(force: false);
        split.Panel2.Controls.Add(_tabs);

        // Shown above the tabs while the selected service can't use its files.
        _accessBar.Dock = DockStyle.Top;
        _accessBar.AutoSize = true;
        _accessBar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _accessBar.ColumnCount = 2;
        _accessBar.RowCount = 1;
        _accessBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _accessBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _accessBar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _accessBar.Visible = false;
        var show = new Button { Text = "Show and fix...", AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(Theme.S(8), 0, 0, Theme.S(6)) };
        show.Click += (_, _) => CheckAccess();
        _accessMessage.ReservedWidth = show.PreferredSize.Width + show.Margin.Horizontal;
        _accessBar.Controls.Add(_accessMessage, 0, 0);
        _accessBar.Controls.Add(show, 1, 0);
        split.Panel2.Controls.Add(_accessBar);
        return split;
    }

    #endregion

    #region Refresh

    /// <summary>Refresh as asked for by the user: reads the folder permissions again too.</summary>
    private void RefreshAll()
    {
        _access.Clear();
        RefreshServices();
    }

    /// <summary>Sets the access report of a service, from the last check while that is recent.</summary>
    private void ReadAccess(RedisServiceInfo service)
    {
        if (_access.TryGetValue(service.Name, out var known) && known.IsCurrent(service))
        {
            service.Access = known.Report;
            return;
        }
        service.Access = ServiceAccess.Check(service, WindowsPermissions.Instance);
        _access[service.Name] = new CheckedAccess(service);
    }

    /// <summary>Reads all services in the background and updates the list.</summary>
    private async void RefreshServices()
    {
        if (_closing)
            return;
        if (_refreshing)
        {
            _refreshAgain = true;
            return;
        }
        _refreshing = true;
        try
        {
            List<RedisServiceInfo> services;
            try
            {
                services = await Task.Run(() =>
                {
                    var found = ServiceScanner.Scan();
                    // Ask each running Redis for PING, all at once.
                    Task.WaitAll(found.Where(s => s.IsRunning && s.Port != null)
                        .Select(s => Task.Run(() => s.Health = RedisProbe.Check(s.Host, s.Port!.Value, s.Password, TimeSpan.FromMilliseconds(800))))
                        .Concat(found.Select(s => Task.Run(() => ReadAccess(s))))
                        .ToArray());
                    return found;
                });
            }
            catch (Exception ex)
            {
                SetStatus("Cannot read the services: " + ServiceOperations.Describe(ex), error: true);
                return;
            }
            if (_closing)
                return;

            _services = services;
            ShowServices();
            _refreshed.Text = $"Updated {DateTime.Now:HH:mm:ss}";
            if (_busy.Count == 0 && DateTime.UtcNow > _statusErrorUntil)
                SetStatus($"{services.Count} Redis service{(services.Count == 1 ? "" : "s")}, {services.Count(s => s.IsRunning)} running.");
        }
        finally
        {
            _refreshing = false;
            if (_refreshAgain && !_closing)
            {
                _refreshAgain = false;
                RefreshServices();
            }
        }
    }

    /// <summary>The list is being updated: a change of the selection isn't the user's.</summary>
    private bool _showingServices;

    private void ShowServices()
    {
        var selectedName = Selected?.Name;
        _showingServices = true;
        _list.BeginUpdate();
        try
        {
            var byName = _list.Items.Cast<ListViewItem>().ToDictionary(i => i.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var service in _services)
            {
                if (!byName.TryGetValue(service.Name, out var item))
                {
                    item = new ListViewItem { Name = service.Name };
                    for (var i = 1; i < _list.Columns.Count; i++)
                        item.SubItems.Add("");
                    _list.Items.Add(item);
                }
                byName.Remove(service.Name);
                item.Tag = service;
                _busy.TryGetValue(service.Name, out var busy);
                SetText(item, 0, service.Name);
                SetText(item, 1, busy ?? service.StatusText);
                var access = service.HasAccessProblem;
                SetText(item, 2, !service.IsRunning ? (access ? "Access problem" : "")
                    : access && (service.Health is Health.Responding or Health.NeedsPassword) ? "Responding, access problem"
                    : service.HealthText);
                SetText(item, 3, service.Port?.ToString() ?? "");
                SetText(item, 4, service.StartModeText);
                SetText(item, 5, service.Account);
                SetText(item, 6, service.KindText);
                SetText(item, 7, service.DisplayName);
                var image = busy != null || (service.Status is not ServiceControllerStatus.Running and not ServiceControllerStatus.Stopped) ? "pending"
                    : service.IsRunning ? (service.Health == Health.NotResponding || access ? "warning" : "running")
                    : service.StoppedWithError ? "failed" : access ? "warning" : "stopped";
                if (item.ImageKey != image)
                    item.ImageKey = image;
                var color = service.IsRunning && service.Health == Health.NotResponding || access ? Theme.Failed : SystemColors.WindowText;
                if (item.SubItems[2].ForeColor != color)
                {
                    item.UseItemStyleForSubItems = false;
                    item.SubItems[2].ForeColor = color;
                }
            }
            foreach (var gone in byName.Values)
                _list.Items.Remove(gone);
            if (_list.ListViewItemSorter == null)
                _list.ListViewItemSorter = new ItemComparer(this);
            _list.Sort();

            if (selectedName != null && _list.Items.ContainsKey(selectedName))
                _list.Items[selectedName].Selected = true;
            else if (_list.SelectedItems.Count == 0 && _list.Items.Count > 0)
                _list.Items[0].Selected = true;
        }
        finally
        {
            _list.EndUpdate();
            _showingServices = false;
        }
        _empty.Visible = _services.Count == 0;
        _empty.BringToFront();
        UpdateActions();
        ShowDetails();
    }

    private static void SetText(ListViewItem item, int column, string text)
    {
        if (item.SubItems[column].Text != text)
            item.SubItems[column].Text = text;
    }

    private void SortBy(int column)
    {
        _sortDescending = column == _sortColumn && !_sortDescending;
        _sortColumn = column;
        _list.Sort();
    }

    private sealed class ItemComparer(MainForm form) : System.Collections.IComparer
    {
        public int Compare(object? x, object? y)
        {
            var a = (ListViewItem)x!;
            var b = (ListViewItem)y!;
            int result;
            if (form._sortColumn == 3)
                result = ((a.Tag as RedisServiceInfo)?.Port ?? 0).CompareTo((b.Tag as RedisServiceInfo)?.Port ?? 0);
            else
                result = string.Compare(a.SubItems[form._sortColumn].Text, b.SubItems[form._sortColumn].Text, StringComparison.CurrentCultureIgnoreCase);
            if (result == 0)
                result = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return form._sortDescending ? -result : result;
        }
    }

    private RedisServiceInfo? Selected => _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as RedisServiceInfo : null;

    private void UpdateActions()
    {
        var service = Selected;
        var busy = service != null && _busy.ContainsKey(service.Name);
        var canChange = _isAdmin && service != null && !busy && !_closeWhenDone;
        _startButton.Enabled = canChange && service!.IsStopped && service.StartMode != StartMode.Disabled;
        // Not while it is starting: a stop sent then can get lost (see ServiceOperations.Stop).
        _stopButton.Enabled = canChange && (service!.IsRunning || service.Status == ServiceControllerStatus.Paused);
        _restartButton.Enabled = canChange && service!.IsRunning;
        _removeButton.Enabled = canChange;
        _startTypeButton.Enabled = canChange;
        _settingsButton.Enabled = canChange && service!.ConfigFileExists;
        _settingsButton.ToolTipText = service != null && !service.ConfigFileExists
            ? "The config file of this service was not found, so its settings can't be shown"
            : "Change the selected service's Redis settings: memory, password, saving data... (Ctrl+E)";
        _accessButton.Enabled = service?.Access != null && !busy && !_closeWhenDone;
        _addButton.Enabled = _isAdmin && !_closeWhenDone;
        _openButton.Enabled = service != null;

        _startButton.ToolTipText = service?.StartMode == StartMode.Disabled
            ? "The service is disabled: change its start type first"
            : "Start the selected service";
    }

    #endregion

    #region Details and events

    private sealed class Detail(string label, string value, Color? color = null, bool mono = false)
    {
        public string Label { get; } = label;
        public string Value { get; } = value;
        public Color? Color { get; } = color;
        public bool Mono { get; } = mono;
        public string Key => $"{Label}\u0001{Value}\u0001{Color}\u0001{Mono}";
    }

    private string? _detailsKey, _detailsFor;

    private void ShowAccessBar(RedisServiceInfo? service)
    {
        var report = service != null && !_busy.ContainsKey(service.Name) ? service.Access : null;
        if (report is { HasProblems: true })
        {
            var problems = report.Problems.ToList();
            _accessMessage.SetMessage(problems[0].Describe(report.Account)
                + (problems.Count > 1 ? $" (and {problems.Count - 1} more)" : ""), Banner.Style.Warning);
        }
        var show = report is { HasProblems: true };
        if (_accessBar.Visible == show)
            return;
        _accessBar.Visible = show;
        if (show)
        {
            // Hidden, the bar had no real width, so its text was wrapped for a
            // narrow one: wrap it again and take the height that needs.
            _accessMessage.Rewrap();
            _accessBar.PerformLayout();
            _accessBar.Parent?.PerformLayout();
        }
    }

    private void ShowDetails()
    {
        ShowAccessBar(Selected);
        var details = DetailsOf(Selected);
        // Rebuild only when something changed, so a selection in the text
        // survives the refresh every few seconds.
        var key = string.Join("\u0002", details.Select(d => d.Key));
        if (key != _detailsKey)
        {
            _detailsKey = key;
            // The same service with a new status: stay where the user scrolled to.
            var scrolled = _detailsFor == Selected?.Name ? -_details.AutoScrollPosition.Y : 0;
            _detailsFor = Selected?.Name;
            _details.SuspendLayout();
            try
            {
                foreach (Control control in _details.Controls.Cast<Control>().ToList())
                    control.Dispose();
                _details.Controls.Clear();
                _details.RowStyles.Clear();
                foreach (var detail in details)
                    AddDetail(detail);
                // Takes the space left below the last line. Not a percentage row:
                // with one, the panel never shows its scroll bar.
                _details.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                _details.Controls.Add(new Label { AutoSize = false, Height = Theme.S(12) }, 0, _details.RowStyles.Count - 1);
                _details.RowCount = _details.RowStyles.Count;
            }
            finally
            {
                _details.ResumeLayout();
            }
            _details.AutoScrollPosition = new Point(0, scrolled);
        }
        LoadEventsIfShown(force: false);
    }

    private List<Detail> DetailsOf(RedisServiceInfo? service)
    {
        var list = new List<Detail>();
        if (service == null)
        {
            list.Add(new Detail("", _services.Count == 0 ? "Add a service to get started." : "Select a service to see its details."));
            return list;
        }

        _busy.TryGetValue(service.Name, out var busy);
        list.Add(new Detail("Service", $"{service.Name}  ({service.DisplayName})"));
        if (service.Description.Length > 0)
            list.Add(new Detail("Description", service.Description));
        var status = busy ?? service.StatusText;
        if (service.ProcessId != 0)
            status += $", process ID {service.ProcessId}";
        if (service.StoppedWithError)
            status += $", last exit: {service.ExitCodeText}";
        list.Add(new Detail("Status", status, service.StoppedWithError ? Theme.Failed : null));
        if (service.IsRunning && service.Port != null)
        {
            list.Add(new Detail("Redis", service.Health switch
            {
                Health.Responding => $"Answers on {service.Host}:{service.Port}",
                Health.NeedsPassword => $"Answers on {service.Host}:{service.Port}, but does not accept the password in redis.conf",
                _ => $"Does not answer on {service.Host}:{service.Port}. It may still be loading its data; if it stays so, check the logs."
            }, service.Health == Health.NotResponding ? Theme.Failed : null));
        }
        list.Add(new Detail("Start type", service.StartModeText));
        list.Add(new Detail("Runs as", service.Account));
        list.Add(new Detail("Wrapper", service.Kind switch
        {
            ServiceKind.RedisService => $"RedisService.exe {service.ExeVersionText}".TrimEnd(),
            ServiceKind.WinSW => $"WinSW ({Path.GetFileName(service.ExePath)}). Start, stop and remove work here; new services use RedisService.",
            ServiceKind.RedisServer => "redis-server.exe registered directly as a service",
            _ => "Unknown program; listed because its name mentions Redis"
        }));
        if (service.RedisVersion != null)
            list.Add(new Detail("Redis version", service.RedisVersion));
        list.Add(new Detail("Port", service.Port?.ToString() ?? "unknown"));
        list.Add(new Detail("Config file", service.ConfigFile == null ? "unknown"
            : service.ConfigFileExists ? service.ConfigFile : service.ConfigFile + "  (missing!)",
            service.ConfigFile != null && !service.ConfigFileExists ? Theme.Failed : null));
        list.Add(new Detail("Data folder", service.DataFolder ?? "unknown"));
        list.Add(new Detail("Log folder", service.LogFolder ?? "none"));
        if (service.RedisLogFile != null)
            list.Add(new Detail("Redis log file", service.RedisLogFile));
        list.Add(new Detail("Program folder", service.ProgramFolder ?? "unknown"));
        list.Add(new Detail("Command line", service.ImagePath, mono: true));
        if (service.Access is { } access)
        {
            var problems = access.Problems.Count();
            var unsure = access.Items.Count(i => i.State == AccessState.NotSure);
            list.Add(new Detail("File access", problems > 0 ? $"{problems} problem{(problems == 1 ? "" : "s")}: click Access... to see and fix"
                : unsure > 0 ? "Can't be checked completely: click Access... to see why"
                : $"OK, {service.Account} can use all its folders and files", problems > 0 ? Theme.Failed : null));
        }
        if (service.Problem != null)
            list.Add(new Detail("Note", service.Problem, Theme.Pending));
        return list;
    }

    private void AddDetail(Detail detail)
    {
        var label = detail.Label;
        var value = detail.Value;
        var color = detail.Color;
        var mono = detail.Mono;
        var row = _details.RowStyles.Count;
        _details.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _details.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            ForeColor = Theme.MutedText,
            Margin = new Padding(0, Theme.S(3), Theme.S(16), Theme.S(3)),
            UseMnemonic = false
        }, 0, row);
        // A borderless read-only text box: looks like a label, but can be selected and copied.
        var text = new TextBox
        {
            Text = value,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = Color.White,
            ForeColor = color ?? SystemColors.WindowText,
            Font = mono ? Theme.MonoFont : Theme.UiFont,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, Theme.S(3), 0, Theme.S(3)),
            TabStop = false
        };
        _details.Controls.Add(text, 1, row);
    }

    private async void LoadEventsIfShown(bool force)
    {
        if (_tabs.SelectedIndex != 1)
            return;
        var service = Selected;
        if (service == null)
        {
            _events.Items.Clear();
            _eventText.Text = "";
            _eventsFor = null;
            return;
        }
        if (!force && _eventsFor == service.Name)
            return;
        _eventsFor = service.Name;
        _events.Items.Clear();
        _eventText.Text = "Reading events...";

        List<EventEntry> entries;
        try
        {
            entries = await Task.Run(() => EventReader.Recent(service, 100));
        }
        catch (Exception ex)
        {
            _eventText.Text = "Cannot read the Event Log: " + ServiceOperations.Describe(ex);
            return;
        }
        if (_eventsFor != service.Name || _closing)
            return; // another service was selected meanwhile

        _events.BeginUpdate();
        try
        {
            _events.Items.Clear();
            foreach (var entry in entries)
            {
                var firstLine = entry.Message.Split('\n')[0].Trim();
                var item = new ListViewItem(entry.Time == DateTime.MinValue ? "" : entry.Time.ToString("yyyy-MM-dd HH:mm:ss"))
                {
                    Tag = entry,
                    ImageKey = entry.Level switch { "Error" or "Critical" => "failed", "Warning" => "warning", _ => "stopped" }
                };
                item.SubItems.Add(entry.Level);
                item.SubItems.Add(entry.Source);
                item.SubItems.Add(entry.Id.ToString());
                item.SubItems.Add(firstLine);
                _events.Items.Add(item);
            }
        }
        finally
        {
            _events.EndUpdate();
        }
        _eventText.Text = entries.Count == 0 ? "No events found for this service." : "";
        if (_events.Items.Count > 0)
            _events.Items[0].Selected = true;
    }

    #endregion

    #region Actions

    /// <summary>
    /// Runs an operation on a service in the background: marks the service
    /// busy, shows progress, then the result, then refreshes.
    /// </summary>
    private async void StartSelected()
    {
        var service = Selected;
        if (service != null)
            await Run(service, "Start", ServiceOperations.Start, showSuccessDialog: false);
    }

    private async Task Run(RedisServiceInfo service, string title, Func<RedisServiceInfo, IProgress<string>, OperationResult> operation, bool showSuccessDialog)
    {
        if (!_isAdmin || _busy.ContainsKey(service.Name))
            return;
        _busy[service.Name] = title switch
        {
            "Start" => "Starting...",
            "Stop" => "Stopping...",
            "Restart" => "Restarting...",
            "Remove" => "Removing...",
            "Settings" => "Saving settings...",
            "Access" => "Fixing access...",
            _ => title + "..."
        };
        ShowServices();
        _progress.Visible = true;
        var progress = new Progress<string>(message => SetStatus(message));
        Action? showResult = null;
        try
        {
            var result = await Task.Run(() => operation(service, progress));
            SetStatus(result.Message + (result.Warning != null ? " " + result.Warning : ""), error: result.Warning != null);
            if (showSuccessDialog || result.Warning != null)
                showResult = () => ResultDialog.Show(this, $"{title}: {service.Name}", result);
        }
        catch (Exception ex)
        {
            SetStatus(ex is OperationFailedException ? ex.Message : $"{title} failed: {ServiceOperations.Describe(ex)}", error: true);
            showResult = () => ResultDialog.ShowFailure(this, $"{title}: {service.Name}", ex);
        }
        Finished(service.Name, showResult);
    }

    /// <summary>
    /// After an operation: the list shows the service as it is now, also
    /// behind the window with the result.
    /// </summary>
    private void Finished(string serviceName, Action? showResult)
    {
        _busy.Remove(serviceName);
        _access.TryRemove(serviceName, out _);
        _progress.Visible = _busy.Count > 0;
        RefreshServices();
        if (_tabs.SelectedIndex == 1)
            LoadEventsIfShown(force: true);
        if (CanShowDialogs)
            showResult?.Invoke();
        CloseIfDone();
    }

    // The service is taken before the question is asked: the list refreshes
    // meanwhile, and the answer must apply to the service it was asked about.
    private async void StopSelected()
    {
        var service = Selected;
        if (service == null || _busy.ContainsKey(service.Name) || !ConfirmInterruption(service, "Stop"))
            return;
        await Run(service, "Stop", ServiceOperations.Stop, showSuccessDialog: false);
    }

    private async void RestartSelected()
    {
        var service = Selected;
        if (service == null || _busy.ContainsKey(service.Name) || !ConfirmInterruption(service, "Restart"))
            return;
        await Run(service, "Restart", ServiceOperations.Restart, showSuccessDialog: false);
    }

    /// <summary>Stopping a running Redis disconnects its clients: ask first.</summary>
    private bool ConfirmInterruption(RedisServiceInfo service, string action)
    {
        var port = service.Port != null ? $" on port {service.Port}" : "";
        var text = $"{action} \"{service.Name}\"?\r\n\r\n" +
                   $"Clients connected to Redis{port} lose their connection{(action == "Restart" ? " until it is back" : "")}. " +
                   "Redis saves its data before it exits, according to the save settings in redis.conf" +
                   (service.ShutdownTimeoutSeconds is int seconds ? $" (it gets up to {seconds} s for that)." : ".");
        return MessageBox.Show(this, text, $"{action} Redis service", MessageBoxButtons.OKCancel, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button1) == DialogResult.OK;
    }

    private async void RemoveSelected()
    {
        var service = Selected;
        if (service == null || _busy.ContainsKey(service.Name))
            return;

        var kept = new List<string>();
        if (service.ConfigFile != null) kept.Add("config file " + service.ConfigFile);
        if (service.DataFolder != null) kept.Add("data folder " + service.DataFolder);
        if (service.LogFolder != null) kept.Add("log folder " + service.LogFolder);
        if (service.ProgramFolder != null) kept.Add("program folder " + service.ProgramFolder);
        var text = $"Remove the service \"{service.Name}\" ({service.DisplayName}) from Windows?\r\n\r\n" +
                   (service.IsStopped ? "" : "It is stopped first: Redis saves its data according to redis.conf, and its clients are disconnected. ") +
                   "Then the service is removed. This can't be undone, but you can add it again later.\r\n\r\n" +
                   "No files are deleted. These stay as they are:\r\n" + string.Join("\r\n", kept.Select(k => "  - " + k));
        if (MessageBox.Show(this, text, "Remove Redis service", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        await Run(service, "Remove", ServiceOperations.Remove, showSuccessDialog: true);
    }

    private async void AddService()
    {
        if (!_isAdmin)
            return;
        List<string> names;
        try
        {
            names = await Task.Run(() =>
            {
                var all = ServiceController.GetServices();
                try { return all.Select(s => s.ServiceName).ToList(); }
                finally { foreach (var s in all) s.Dispose(); }
            });
        }
        catch (Exception ex)
        {
            ResultDialog.ShowFailure(this, "Add a Redis service", ex);
            return;
        }

        InstallRequest? request;
        // The installed Redis services count as taken names too.
        names.AddRange(_services.Select(s => s.Name));
        using (var dialog = new AddServiceForm(_services, names))
        {
            if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Request == null)
                return;
            request = dialog.Request;
        }

        _busy[request.ServiceName] = "Installing...";
        _progress.Visible = true;
        var progress = new Progress<string>(message => SetStatus(message));
        Action showResult;
        try
        {
            var result = await Task.Run(() => ServiceSetup.Install(request, progress));
            SetStatus(result.Message, error: result.Warning != null);
            showResult = () => ResultDialog.Show(this, $"Add: {request.ServiceName}", result);
        }
        catch (Exception ex)
        {
            SetStatus(ex is OperationFailedException ? ex.Message : "Install failed: " + ServiceOperations.Describe(ex), error: true);
            showResult = () => ResultDialog.ShowFailure(this, $"Add: {request.ServiceName}", ex);
        }
        Finished(request.ServiceName, showResult);
    }

    /// <summary>
    /// Opens the settings window; if the user saves, writes redis.conf (and
    /// restarts) in the background like the other operations.
    /// </summary>
    private async void EditSettings()
    {
        var service = Selected;
        if (!_isAdmin || service == null || _busy.ContainsKey(service.Name) || service.ConfigFile == null)
            return;

        SavePlan? plan;
        try
        {
            var listening = await Task.Run(ServiceSetup.ListeningPorts);
            // Which databases hold data, so the editor can stop a too-low "databases".
            var usedDatabases = service.IsRunning && service.Port is int port
                ? await Task.Run(() => RedisProbe.UsedDatabases(service.Host, port, service.Password, TimeSpan.FromSeconds(1)))
                : null;
            using var editor = new ConfigEditorForm(service, _services, listening, usedDatabases);
            if (editor.ShowDialog(this) != DialogResult.OK || editor.Plan == null)
                return;
            plan = editor.Plan;
        }
        catch (Exception ex)
        {
            if (CanShowDialogs)
                ResultDialog.ShowFailure(this, $"Settings: {service.Name}", ex);
            return;
        }

        await Run(service, "Settings", (s, progress) => ConfigSaver.Apply(plan, progress, WindowsServiceControl.Instance), showSuccessDialog: true);
    }

    /// <summary>
    /// Shows what the service's account may do with its files, read just now;
    /// if the user clicks Fix, grants what is missing and offers to start a
    /// stopped service.
    /// </summary>
    private async void CheckAccess()
    {
        var service = Selected;
        if (service == null || _busy.ContainsKey(service.Name))
            return;
        try
        {
            var report = await Task.Run(() => ServiceAccess.Check(service, WindowsPermissions.Instance));
            if (report == null || _closing)
                return;
            using var dialog = new AccessForm(service, report, canChange: _isAdmin);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
        }
        catch (Exception ex)
        {
            if (CanShowDialogs)
                ResultDialog.ShowFailure(this, $"Access: {service.Name}", ex);
            return;
        }

        var isFixed = false;
        await Run(service, "Access", (s, progress) =>
        {
            var result = ServiceAccess.Fix(s, WindowsPermissions.Instance, progress);
            isFixed = !s.HasAccessProblem;
            return result;
        }, showSuccessDialog: true);

        if (isFixed && service.IsStopped && service.StartMode != StartMode.Disabled && CanShowDialogs && !_busy.ContainsKey(service.Name)
            && MessageBox.Show(this, $"Start \"{service.Name}\" now?", "Start Redis service", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            await Run(service, "Start", ServiceOperations.Start, showSuccessDialog: false);
    }

    private async void SetStartMode(StartMode mode)
    {
        var service = Selected;
        if (service == null || _busy.ContainsKey(service.Name) || service.StartMode == mode)
            return;
        _busy[service.Name] = "Changing start type...";
        try
        {
            var result = await Task.Run(() => ServiceOperations.SetStartMode(service, mode));
            SetStatus(result.Message);
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, error: true);
            if (CanShowDialogs)
                ResultDialog.ShowFailure(this, $"Start type: {service.Name}", ex);
        }
        finally
        {
            _busy.Remove(service.Name);
            CloseIfDone();
        }
        RefreshServices();
    }

    private void OpenFile(string? path, string what)
    {
        if (path == null || !File.Exists(path))
        {
            MessageBox.Show(this, $"The {what} {path} does not exist (yet).", "Redis Manager", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        // Notepad, not the file association: .conf files often have none.
        Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), RedisPaths.QuoteArgument(path));
    }

    private void OpenFolder(string? path, string what)
    {
        if (path == null || !Directory.Exists(path))
        {
            MessageBox.Show(this, $"The {what} {path} does not exist (yet). Redis creates it when it first needs it.", "Redis Manager",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), RedisPaths.QuoteArgument(path));
    }

    /// <summary>Opens redis-cli for the service in a command prompt window.</summary>
    private void OpenCli(RedisServiceInfo service)
    {
        var cli = Path.Combine(service.ProgramFolder ?? "", "redis-cli.exe");
        if (!File.Exists(cli))
        {
            MessageBox.Show(this, $"redis-cli.exe is not in {service.ProgramFolder}.", "Redis Manager", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var title = new string(service.Name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.').ToArray());
        var command = $"title redis-cli {title} & \"{cli}\" -h {service.Host} -p {service.Port}";
        var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/k \"{command}\"")
        {
            UseShellExecute = false,
            WorkingDirectory = service.ProgramFolder
        };
        // The password goes in the environment, not on the command line, where other users could see it.
        if (!string.IsNullOrEmpty(service.Password))
            startInfo.EnvironmentVariables["REDISCLI_AUTH"] = service.Password;
        Process.Start(startInfo)?.Dispose();
    }

    /// <summary>Event Viewer with a filter for the "Redis" source.</summary>
    private void OpenEventViewer()
    {
        var view = Path.Combine(Path.GetTempPath(), "RedisManager-events.xml");
        File.WriteAllText(view,
            "<ViewerConfig><QueryConfig><QueryParams><UserQuery /></QueryParams><QueryNode><Name>Redis events</Name>" +
            "<Description>Events of the Redis services (source Redis)</Description><QueryList><Query Id=\"0\" Path=\"Application\">" +
            "<Select Path=\"Application\">*[System[Provider[@Name='Redis']]]</Select></Query></QueryList></QueryNode></QueryConfig></ViewerConfig>");
        Process.Start(Path.Combine(Environment.SystemDirectory, "eventvwr.exe"), "/v:" + RedisPaths.QuoteArgument(view));
    }

    private void ShowAbout()
    {
        var text =
            $"Redis Manager {BuildInfo.Version}\r\n\r\n" +
            $"Shipped with:    Redis {BuildInfo.RedisVersion}\r\n" +
            $"Build commit:    {BuildInfo.Commit}\r\n" +
            $"Toolchain lock:  sha256 {BuildInfo.ToolchainLockSha256}\r\n" +
            $".NET Framework:  {Environment.Version}\r\n" +
            $"Program folder:  {ServiceSetup.ProgramFolder}\r\n\r\n" +
            "Source: https://github.com/pveiga2/redis-windows\r\n" +
            "Started as a fork of https://github.com/redis-windows/redis-windows; thanks to its team.\r\n" +
            "Not an official Redis Ltd release.\r\n" +
            "Provided \"AS IS\" under the Apache License 2.0, without warranty of any kind\r\n" +
            "and with no claim that it is fit for production. Use at your own risk.";
        ResultDialog.Show(this, "About Redis Manager", ResultDialog.Kind.Success, "Redis Manager: manage the Redis services on this PC.", null, text);
    }

    private void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ResultDialog.ShowFailure(this, "Redis Manager", ex);
        }
    }

    #endregion

    private DateTime _statusErrorUntil;

    private void SetStatus(string text, bool error = false)
    {
        _status.Text = text.Replace("\r\n", " ").Replace('\n', ' ');
        _status.ForeColor = error ? Theme.Failed : SystemColors.ControlText;
        // An error stays readable for a minute before the summary replaces it.
        _statusErrorUntil = error ? DateTime.UtcNow.AddMinutes(1) : DateTime.MinValue;
    }

    private bool CanShowDialogs => !_closing && !IsDisposed;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F5:
                RefreshAll();
                if (_tabs.SelectedIndex == 1)
                    LoadEventsIfShown(force: true);
                return true;
            case Keys.Control | Keys.E when _settingsButton.Enabled:
                EditSettings();
                return true;
            case Keys.Control | Keys.N when _addButton.Enabled:
                AddService();
                return true;
            case Keys.Delete when _removeButton.Enabled && _list.Focused:
                RemoveSelected();
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Close as soon as the running operations have finished.</summary>
    private bool _closeWhenDone;

    /// <summary>
    /// Never closes in the middle of an operation: a restart or saved settings
    /// are several steps, and it is this program that starts Redis again (or
    /// puts the old settings back) at the end.
    /// </summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_busy.Count > 0 && e.CloseReason != CloseReason.WindowsShutDown)
        {
            e.Cancel = true;
            // Not asked again, and not asked when another program closes the window.
            if (_closeWhenDone || e.CloseReason != CloseReason.UserClosing)
            {
                _closeWhenDone = true;
                return;
            }
            var text = $"Still working on: {string.Join(", ", _busy.Select(b => $"{b.Key} ({b.Value.TrimEnd('.').ToLowerInvariant()})"))}.\r\n\r\n" +
                       "Redis Manager has to finish this first; closing now could leave Redis stopped. Close it by itself as soon as it's done?";
            _closeWhenDone = MessageBox.Show(this, text, "Redis Manager", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            UpdateActions(); // nothing new once it is about to close
            CloseIfDone(); // it may have finished while the question was open
            return;
        }
        _closing = true;
        _timer.Stop();
        base.OnFormClosing(e);
    }

    /// <summary>After every operation: closes the window if the user asked for that meanwhile.</summary>
    private void CloseIfDone()
    {
        if (_closeWhenDone && _busy.Count == 0 && !_closing && IsHandleCreated)
            BeginInvoke(new Action(Close)); // not from inside another event
    }

    private static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>No flicker when the list updates every few seconds.</summary>
    private sealed class DoubleBufferedListView : ListView
    {
        public DoubleBufferedListView()
        {
            DoubleBuffered = true;
        }
    }
}
