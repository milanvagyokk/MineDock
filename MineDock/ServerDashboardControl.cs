using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal sealed class ServerDashboardControl : UserControl
{
    private static readonly Regex PlayerRegex = new(@"There are (\d+) of a max(?: of)? (\d+) players online", RegexOptions.Compiled);

    private readonly MinecraftServerProfileStore _store = new();
    private readonly MinecraftServerController _controller = new();
    private readonly List<MinecraftServerProfile> _profiles;
    private readonly Panel _pageHost = new();
    private readonly Dictionary<string, SidebarNavButton> _navButtons = new();
    private readonly Label _pageTitle = new();
    private readonly Label _pageSubtitle = new();
    private readonly SidebarStatus _sidebarStatus = new();
    private readonly PickerButton _serverPicker = new();
    private readonly RichTextBox _console = new();
    private readonly TextBox _commandInput = new();
    private readonly ModernButton _startButton = new();
    private readonly ModernButton _stopButton = new();
    private readonly ModernButton _restartButton = new();
    private readonly System.Windows.Forms.Timer _metricsTimer = new() { Interval = 1000 };
    private StatCard? _statusCard;
    private StatCard? _playersCard;
    private StatCard? _memoryCard;
    private StatCard? _cpuCard;
    private StatCard? _uptimeCard;
    private Panel? _consoleTopBar;
    private Bitmap? _appIcon;
    private MinecraftServerProfile? _selectedProfile;
    private string _javaExecutable = "java";
    private string _playersText = "0 online";
    private string? _settingsSavedMessage;
    private string _currentPage = "Dashboard";
    private readonly PlayitApiClient _playitApi = new();
    private readonly PlayitAgentManager _playitAgent = new();
    private readonly System.Windows.Forms.Timer _playitTimer = new() { Interval = 4000 };
    private string? _playitSecret;
    private string? _playitAgentId;
    private IReadOnlyList<PlayitTunnel> _playitTunnels = Array.Empty<PlayitTunnel>();
    private DateTime _playitLastFetch = DateTime.MinValue;
    private string _playitSignature = string.Empty;
    private bool _playitBusy;
    private string _playitBusyText = string.Empty;
    private string? _playitMessage;
    private Color _playitMessageColor = UiTheme.Muted;
    private string? _playitClaimLink;
    private string? _playitClaimCode;
    private string? _playitClaimStatus;
    private CancellationTokenSource? _playitClaimCts;
    private TextBox? _playitKeyBox;
    private CardPanel? _playitHero;

    public bool IsServerRunning => _controller.IsRunning;

    public ServerDashboardControl(IReadOnlyDictionary<string, byte[]> loadedAssets)
    {
        Dock = DockStyle.Fill;
        BackColor = UiTheme.Background;
        _profiles = _store.Load();
        LoadJavaPreference();
        LoadAppIcon(loadedAssets);
        BuildShell();
        RefreshPicker();
        ShowPage("Dashboard");
        _controller.OutputReceived += HandleServerOutput;
        _controller.StateChanged += HandleServerStateChanged;
        _metricsTimer.Tick += (_, _) => RefreshServerStatus();
        _metricsTimer.Start();
        _playitSecret = _playitAgent.LoadSecret();
        _playitAgent.StateChanged += HandlePlayitAgentStateChanged;
        _playitTimer.Tick += async (_, _) => await PollPlayitAsync();
        _playitTimer.Start();
        if (_playitSecret is not null) _ = InitializePlayitAsync();
    }

    private void LoadAppIcon(IReadOnlyDictionary<string, byte[]> loadedAssets)
    {
        var iconPath = Path.Combine("Img", "icon.ico");
        if (!loadedAssets.TryGetValue(iconPath, out var iconData)) return;
        try
        {
            using var stream = new MemoryStream(iconData);
            using var icon = new Icon(stream, new Size(64, 64));
            _appIcon = icon.ToBitmap();
        }
        catch (ArgumentException)
        {
            _appIcon = null;
        }
    }

    public async Task StopRunningServerAsync()
    {
        await _controller.StopAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _metricsTimer.Stop();
            _playitTimer.Stop();
            _playitClaimCts?.Cancel();
            _playitClaimCts?.Dispose();
            _playitAgent.StateChanged -= HandlePlayitAgentStateChanged;
            _playitAgent.Dispose();
            _playitApi.Dispose();
            _controller.Dispose();
            DetachPinnedControls();
            _console.Dispose();
            _commandInput.Dispose();
            _startButton.Dispose();
            _stopButton.Dispose();
            _restartButton.Dispose();
            _appIcon?.Dispose();
        }

        base.Dispose(disposing);
    }

    private void BuildShell()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Background,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(BuildSidebar(), 0, 0);
        root.Controls.Add(BuildMainArea(), 1, 0);
        Controls.Add(root);
    }

    private Control BuildSidebar()
    {
        var sidebar = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Sidebar, Margin = Padding.Empty };
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(32, 35, 46));
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = UiTheme.Sidebar,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));

        var brand = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Sidebar, Margin = Padding.Empty };
        var iconBox = new PictureBox
        {
            Size = new Size(30, 30),
            Location = new Point(22, 26),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = UiTheme.Sidebar,
            TabStop = false
        };
        if (_appIcon is not null) iconBox.Image = _appIcon;
        var name = new Label
        {
            Text = "MineDock",
            AutoSize = true,
            ForeColor = UiTheme.Text,
            Font = UiTheme.Bold12,
            BackColor = UiTheme.Sidebar,
            Location = new Point(61, 21)
        };
        var tag = new Label
        {
            Text = "LOCAL SERVER MANAGER",
            AutoSize = true,
            ForeColor = UiTheme.Muted,
            Font = UiTheme.Bold8,
            BackColor = UiTheme.Sidebar,
            Location = new Point(62, 44)
        };
        brand.Controls.AddRange(new Control[] { iconBox, name, tag });
        if (_appIcon is null)
        {
            brand.Paint += (_, e) => UiIcons.Draw(e.Graphics, new RectangleF(24, 28, 26, 26), UiIcon.Servers, UiTheme.AccentBright, 1.7f);
        }

        var caption = new Label
        {
            Text = "MENU",
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(108, 115, 134),
            Font = UiTheme.Bold8,
            BackColor = UiTheme.Sidebar,
            TextAlign = ContentAlignment.BottomLeft,
            Padding = new Padding(24, 0, 0, 6),
            Margin = Padding.Empty
        };

        var nav = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = UiTheme.Sidebar,
            Margin = Padding.Empty,
            Padding = new Padding(14, 8, 14, 8)
        };
        foreach (var page in new[] { "Dashboard", "Servers", "Console", "Server files", "Playit.gg", "Settings" })
        {
            var button = new SidebarNavButton
            {
                Text = page,
                IconKind = IconForPage(page),
                Size = new Size(212, 44),
                ContainerColor = UiTheme.Sidebar
            };
            button.Click += async (_, _) =>
            {
                ShowPage(page);
                if (page == "Playit.gg") await RefreshPlayitOnOpenAsync();
            };
            _navButtons[page] = button;
            nav.Controls.Add(button);
        }

        _sidebarStatus.Dock = DockStyle.Fill;
        _sidebarStatus.ContainerColor = UiTheme.Sidebar;
        _sidebarStatus.Margin = Padding.Empty;

        layout.Controls.Add(brand, 0, 0);
        layout.Controls.Add(caption, 0, 1);
        layout.Controls.Add(nav, 0, 2);
        layout.Controls.Add(_sidebarStatus, 0, 3);
        sidebar.Controls.Add(layout);
        return sidebar;
    }

    private static UiIcon IconForPage(string page) => page switch
    {
        "Dashboard" => UiIcon.Dashboard,
        "Servers" => UiIcon.Servers,
        "Console" => UiIcon.Console,
        "Server files" => UiIcon.Files,
        "Playit.gg" => UiIcon.Globe,
        _ => UiIcon.Settings
    };

    private Control BuildMainArea()
    {
        var area = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Background,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        area.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        area.RowStyles.Add(new RowStyle(SizeType.Absolute, 98));
        area.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Background, Margin = Padding.Empty };
        _pageTitle.Text = "Dashboard";
        _pageTitle.AutoSize = true;
        _pageTitle.ForeColor = UiTheme.Text;
        _pageTitle.Font = UiTheme.Bold20;
        _pageTitle.BackColor = UiTheme.Background;
        _pageTitle.Location = new Point(26, 14);
        _pageSubtitle.AutoSize = true;
        _pageSubtitle.ForeColor = UiTheme.Muted;
        _pageSubtitle.Font = UiTheme.Regular95;
        _pageSubtitle.BackColor = UiTheme.Background;
        _pageSubtitle.Location = new Point(29, 57);

        _serverPicker.Size = new Size(232, 40);
        _serverPicker.ContainerColor = UiTheme.Background;
        _serverPicker.FillColor = UiTheme.Surface;
        _serverPicker.Font = UiTheme.Regular95;
        _serverPicker.Click += (_, _) => ShowServerMenu();

        var addButton = new ModernButton
        {
            Text = "Add server",
            IconKind = UiIcon.Plus,
            Style = ButtonStyle.Primary,
            Size = new Size(138, 40),
            ContainerColor = UiTheme.Background
        };
        addButton.Click += (_, _) => AddServer();

        header.Controls.AddRange(new Control[] { _pageTitle, _pageSubtitle, _serverPicker, addButton });
        header.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.BorderSoft);
            e.Graphics.DrawLine(pen, 26, header.Height - 1, header.Width - 26, header.Height - 1);
        };
        header.Resize += (_, _) =>
        {
            addButton.Location = new Point(header.Width - 28 - addButton.Width, 26);
            _serverPicker.Location = new Point(addButton.Left - 10 - _serverPicker.Width, 26);
        };

        _pageHost.Dock = DockStyle.Fill;
        _pageHost.BackColor = UiTheme.Background;

        area.Controls.Add(header, 0, 0);
        area.Controls.Add(_pageHost, 0, 1);
        return area;
    }

    private void DetachPinnedControls()
    {
        foreach (var control in new Control[] { _console, _commandInput, _startButton, _stopButton, _restartButton })
        {
            control.Parent?.Controls.Remove(control);
        }
    }

    private void ResetStatCards()
    {
        _statusCard = null;
        _playersCard = null;
        _memoryCard = null;
        _cpuCard = null;
        _uptimeCard = null;
        _consoleTopBar = null;
    }

    private void ShowPage(string page)
    {
        _currentPage = page;
        _pageTitle.Text = page;
        _pageSubtitle.Text = page switch
        {
            "Dashboard" => "Manage your Minecraft server from one place.",
            "Servers" => "Overview of all your Minecraft servers.",
            "Console" => "Live server output and command line.",
            "Server files" => "Browse the server folder and your Downloads folder.",
            "Playit.gg" => "Share your Minecraft server online without port forwarding.",
            "Settings" => "Configure the local server profile and runtime.",
            _ => string.Empty
        };
        foreach (var pair in _navButtons)
        {
            pair.Value.Active = string.Equals(pair.Key, page, StringComparison.Ordinal);
        }

        DetachPinnedControls();
        _pageHost.SuspendLayout();
        while (_pageHost.Controls.Count > 0)
        {
            var old = _pageHost.Controls[0];
            _pageHost.Controls.RemoveAt(0);
            old.Dispose();
        }
        ResetStatCards();

        Control view = page switch
        {
            "Servers" => BuildServersPage(),
            "Console" => BuildConsolePage(),
            "Server files" => BuildFilesPage(),
            "Playit.gg" => BuildPlayitPage(),
            "Settings" => BuildSettingsPage(),
            _ => BuildDashboardPage()
        };
        view.Dock = DockStyle.Fill;
        _pageHost.Controls.Add(view);
        _pageHost.ResumeLayout();
        RefreshServerStatus();
    }

    private Control BuildDashboardPage()
    {
        var page = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = UiTheme.Background,
            Padding = new Padding(28, 14, 28, 24)
        };
        if (_selectedProfile is null)
        {
            page.Controls.Add(BuildEmptyState("Your server dashboard starts here", "Add a local Minecraft server JAR to manage its process, console, settings, and files from MineDock."));
            return page;
        }

        var profile = _selectedProfile;
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = UiTheme.Background,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 4; i++) content.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var hero = new HeroCard
        {
            Dock = DockStyle.Fill,
            Height = 196,
            Margin = new Padding(0, 0, 0, 18),
            TitleText = profile.Name,
            MetaText = BuildMetaText(profile),
            AddressText = $"localhost:{profile.Port}",
            StatusText = _controller.IsRunning ? "Running" : "Offline",
            StatusColor = _controller.IsRunning ? UiTheme.Success : UiTheme.Warning
        };
        StyleActionButton(_startButton, ButtonStyle.Success, UiIcon.Play, "Start server", 148, HeroCard.FillColor);
        _startButton.Click -= StartButtonClick;
        _startButton.Click += StartButtonClick;
        StyleActionButton(_stopButton, ButtonStyle.Danger, UiIcon.Stop, "Stop", 98, HeroCard.FillColor);
        _stopButton.Click -= StopButtonClick;
        _stopButton.Click += StopButtonClick;
        StyleActionButton(_restartButton, ButtonStyle.Secondary, UiIcon.Restart, "Restart", 120, HeroCard.FillColor);
        _restartButton.Click -= RestartButtonClick;
        _restartButton.Click += RestartButtonClick;
        var openFolder = new ModernButton
        {
            Text = "Open folder",
            IconKind = UiIcon.FolderOpen,
            Style = ButtonStyle.Ghost,
            Size = new Size(140, 40),
            ContainerColor = HeroCard.FillColor
        };
        openFolder.Click += (_, _) => OpenServerFolder();
        hero.Controls.AddRange(new Control[] { _startButton, _stopButton, _restartButton, openFolder });
        content.Controls.Add(hero, 0, 0);

        var stats = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 116,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = UiTheme.Background,
            Margin = new Padding(0, 0, 0, 18),
            Padding = Padding.Empty
        };
        for (var i = 0; i < 5; i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
        stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _statusCard = new StatCard { Caption = "STATUS", Value = "Offline", SubText = "Server stopped", AccentColor = UiTheme.Warning, IconKind = UiIcon.Servers, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 0) };
        _playersCard = new StatCard { Caption = "PLAYERS", Value = "0 online", SubText = "Players online", AccentColor = UiTheme.Cyan, IconKind = UiIcon.Users, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 0) };
        _memoryCard = new StatCard { Caption = "JAVA MEMORY", Value = "—", SubText = $"Limit {profile.MemoryMb:N0} MB", AccentColor = UiTheme.AccentBright, IconKind = UiIcon.Chip, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 0) };
        _cpuCard = new StatCard { Caption = "JAVA CPU", Value = "—", SubText = CpuLimitText(profile.CpuLimitPercent), AccentColor = UiTheme.Blue, IconKind = UiIcon.Activity, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 0) };
        _uptimeCard = new StatCard { Caption = "UPTIME", Value = "—", SubText = "Not running", AccentColor = UiTheme.Pink, IconKind = UiIcon.Clock, Dock = DockStyle.Fill, Margin = Padding.Empty };
        stats.Controls.Add(_statusCard, 0, 0);
        stats.Controls.Add(_playersCard, 1, 0);
        stats.Controls.Add(_memoryCard, 2, 0);
        stats.Controls.Add(_cpuCard, 3, 0);
        stats.Controls.Add(_uptimeCard, 4, 0);
        content.Controls.Add(stats, 0, 1);

        var columns = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 250,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Background,
            Margin = new Padding(0, 0, 0, 14),
            Padding = Padding.Empty
        };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));
        columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        var software = string.IsNullOrWhiteSpace(profile.SoftwareName) ? "Local server" : profile.SoftwareName;
        var version = string.IsNullOrWhiteSpace(profile.SoftwareVersion) ? "—" : profile.SoftwareVersion;
        var infoRows = new List<(string Label, string Value)>
        {
            ("Software", software),
            ("Version", version),
            ("Server port", profile.Port.ToString()),
            ("Memory limit", $"{profile.MemoryMb:N0} MB"),
            ("Java runtime", JavaFor(profile)),
            ("Server folder", ShortenPath(profile.DirectoryPath))
        };
        var publicTunnel = FindTunnelForPort(profile.Port);
        if (_playitSecret is not null && publicTunnel is not null && !string.IsNullOrWhiteSpace(publicTunnel.DisplayAddress))
        {
            infoRows.Add(("Public address", publicTunnel.DisplayAddress));
        }
        var info = new InfoCard
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 9, 0),
            Title = "Server overview",
            ContainerColor = UiTheme.Background,
            Rows = infoRows
        };
        var jarReady = File.Exists(profile.JarPath);
        var checklist = new ChecklistCard
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(9, 0, 0, 0),
            Title = "Getting started",
            ContainerColor = UiTheme.Background,
            Footer = "Open the Playit.gg page to share your server online without router port forwarding.",
            Items = new List<(string Text, bool Done, string Detail)>
            {
                ("Minecraft EULA accepted", profile.EulaAccepted, profile.EulaAccepted ? "Accepted for this server" : "Open Settings and accept the EULA"),
                ("Server file ready", jarReady, jarReady ? profile.JarFileName : "Server JAR is missing"),
                ("Java runtime configured", !string.IsNullOrWhiteSpace(JavaFor(profile)), JavaFor(profile)),
                ("Local address", true, $"localhost:{profile.Port}")
            }
        };
        columns.Controls.Add(info, 0, 0);
        columns.Controls.Add(checklist, 1, 0);
        content.Controls.Add(columns, 0, 2);

        var note = new Label
        {
            Text = "Local hosting  ·  The server runs on this PC. Open the Playit.gg page to share it online.",
            AutoSize = false,
            Height = 24,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Background,
            Font = UiTheme.Small85,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty
        };
        content.Controls.Add(note, 0, 3);

        page.Controls.Add(content);
        return page;
    }

    private static string BuildMetaText(MinecraftServerProfile profile)
    {
        var parts = new List<string>
        {
            string.IsNullOrWhiteSpace(profile.SoftwareName) ? "Local server" : profile.SoftwareName
        };
        if (!string.IsNullOrWhiteSpace(profile.SoftwareVersion)) parts.Add($"Version {profile.SoftwareVersion}");
        parts.Add($"{profile.MemoryMb:N0} MB allocated");
        return string.Join("   ·   ", parts);
    }

    private static void StyleActionButton(ModernButton button, ButtonStyle style, UiIcon icon, string text, int width, Color containerColor)
    {
        button.Text = text;
        button.Style = style;
        button.IconKind = icon;
        button.Size = new Size(width, 40);
        button.ContainerColor = containerColor;
        button.Enabled = true;
    }

    private Control BuildServersPage()
    {
        var page = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = UiTheme.Background,
            Padding = new Padding(28, 16, 28, 24)
        };
        if (_profiles.Count == 0)
        {
            page.Controls.Add(BuildEmptyState("No servers yet", "Add a local Minecraft server JAR to manage its process, console, settings, and files from MineDock."));
            return page;
        }

        var grid = new FlowLayoutPanel
        {
            Location = new Point(28, 18),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = UiTheme.Background,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        foreach (var profile in _profiles)
        {
            var running = _controller.IsRunning && profile.Id == _selectedProfile?.Id;
            var card = new ServerCard
            {
                TitleText = profile.Name,
                MetaText = string.IsNullOrWhiteSpace(profile.SoftwareName) ? "Local JAR" : $"{profile.SoftwareName}  ·  {profile.SoftwareVersion}",
                PortText = profile.Port.ToString(),
                MemoryText = $"{profile.MemoryMb:N0} MB",
                PathText = ShortenPath(profile.DirectoryPath),
                StatusText = running ? "Running" : "Offline",
                StatusColor = running ? UiTheme.Success : UiTheme.Warning
            };
            var captured = profile;
            card.Click += (_, _) => SelectProfile(captured);
            grid.Controls.Add(card);
        }
        page.Controls.Add(grid);
        void Fit() => grid.MaximumSize = new Size(Math.Max(320, page.ClientSize.Width - 56), 0);
        page.Resize += (_, _) => Fit();
        Fit();
        return page;
    }

    private Control BuildEmptyState(string title, string description)
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Background };
        var card = new CardPanel
        {
            Size = new Size(620, 350),
            BackColor = UiTheme.Surface,
            CornerRadius = 18,
            BackdropColor = UiTheme.Background
        };
        var appIcon = _appIcon;
        card.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var tile = new RectangleF((card.Width - 76) / 2f, 38, 76, 76);
            using (var tilePath = UiTheme.Rounded(tile, 20))
            using (var tileBrush = new SolidBrush(UiTheme.AccentSoft)) g.FillPath(tileBrush, tilePath);
            if (appIcon is not null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(appIcon, new Rectangle((card.Width - 46) / 2, 53, 46, 46));
            }
            else
            {
                UiIcons.Draw(g, new RectangleF((card.Width - 34) / 2f, 59, 34, 34), UiIcon.Files, UiTheme.AccentBright, 1.8f);
            }
        };
        var titleLabel = new Label
        {
            Text = title,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = UiTheme.Text,
            BackColor = UiTheme.Surface,
            Font = UiTheme.Bold16,
            Bounds = new Rectangle(30, 132, 560, 34)
        };
        var descLabel = new Label
        {
            Text = description,
            AutoSize = false,
            TextAlign = ContentAlignment.TopCenter,
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Surface,
            Font = UiTheme.Regular95,
            Bounds = new Rectangle(80, 172, 460, 48)
        };
        var add = new ModernButton
        {
            Text = "Add a Minecraft server",
            IconKind = UiIcon.Plus,
            Style = ButtonStyle.Primary,
            Size = new Size(240, 44),
            ContainerColor = UiTheme.Surface,
            Location = new Point((620 - 240) / 2, 238)
        };
        add.Click += (_, _) => AddServer();
        var requirement = new Label
        {
            Text = "Requires Java on this PC and a Minecraft server .jar file.",
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Surface,
            Font = UiTheme.Small85,
            Bounds = new Rectangle(30, 302, 560, 24)
        };
        card.Controls.AddRange(new Control[] { titleLabel, descLabel, add, requirement });
        void Center() => card.Location = new Point(
            Math.Max(20, (panel.ClientSize.Width - card.Width) / 2),
            Math.Max(20, (panel.ClientSize.Height - card.Height) / 2 - 12));
        panel.Resize += (_, _) => Center();
        panel.Controls.Add(card);
        Center();
        return panel;
    }

    private static string ShortenPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "—";
        var parts = path.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 2) return path;
        return "…\\" + string.Join("\\", parts.TakeLast(2));
    }

    private Control BuildConsolePage()
    {
        var page = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Background, Padding = new Padding(28, 8, 28, 24) };
        if (_selectedProfile is null)
        {
            page.Controls.Add(BuildEmptyState("No console yet", "Add a server first. Then its live console and command line appear here."));
            return page;
        }

        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(18, 20, 27),
            BorderColor = UiTheme.Border,
            CornerRadius = 14,
            ClipToRounded = true,
            BackdropColor = UiTheme.Background
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.FromArgb(18, 20, 27),
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));

        var topBar = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(22, 24, 33), Margin = Padding.Empty };
        topBar.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(topBar.BackColor);
            using (var red = new SolidBrush(Color.FromArgb(235, 98, 98))) g.FillEllipse(red, 16, 18, 10, 10);
            using (var yellow = new SolidBrush(Color.FromArgb(233, 168, 82))) g.FillEllipse(yellow, 32, 18, 10, 10);
            using (var green = new SolidBrush(Color.FromArgb(63, 207, 142))) g.FillEllipse(green, 48, 18, 10, 10);
            TextRenderer.DrawText(g, "SERVER CONSOLE", UiTheme.Bold8, new Rectangle(74, 0, 220, topBar.Height), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            var running = _controller.IsRunning;
            var stateText = running ? "Connected" : "Idle";
            var stateColor = running ? UiTheme.Success : UiTheme.Muted;
            TextRenderer.DrawText(g, stateText, UiTheme.Bold85, new Rectangle(topBar.Width - 210, 0, 112, topBar.Height), stateColor, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            using var line = new Pen(UiTheme.BorderSoft);
            g.DrawLine(line, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
        };
        _consoleTopBar = topBar;
        var clear = new ModernButton { Text = "Clear", Style = ButtonStyle.Ghost, Size = new Size(78, 30), ContainerColor = Color.FromArgb(22, 24, 33) };
        clear.Click += (_, _) => _console.Clear();
        topBar.Controls.Add(clear);
        topBar.Resize += (_, _) => clear.Location = new Point(topBar.Width - clear.Width - 12, (topBar.Height - clear.Height) / 2);

        var consoleHost = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Terminal, Padding = new Padding(14, 8, 8, 8), Margin = Padding.Empty };
        _console.Dock = DockStyle.Fill;
        _console.BorderStyle = BorderStyle.None;
        _console.ReadOnly = true;
        _console.BackColor = UiTheme.Terminal;
        _console.ForeColor = Color.FromArgb(201, 209, 227);
        _console.Font = UiTheme.Mono105;
        _console.DetectUrls = false;
        _console.WordWrap = true;
        _console.HideSelection = false;
        UiTheme.UseDarkScrollbars(_console);
        consoleHost.Controls.Add(_console);

        var inputRow = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(22, 24, 33), Margin = Padding.Empty };
        inputRow.Paint += (_, e) =>
        {
            using var line = new Pen(UiTheme.BorderSoft);
            e.Graphics.DrawLine(line, 0, 0, inputRow.Width, 0);
        };
        _commandInput.BorderStyle = BorderStyle.None;
        _commandInput.Font = UiTheme.Mono10;
        _commandInput.PlaceholderText = "Type a server command and press Enter…";
        var inputHost = new FieldHost(_commandInput, Color.FromArgb(22, 24, 33))
        {
            FillColor = UiTheme.Input,
            CornerRadius = 10,
            Prompt = "›"
        };
        var send = new ModernButton { Text = "Send", Style = ButtonStyle.Primary, Size = new Size(92, 40), ContainerColor = Color.FromArgb(22, 24, 33) };
        send.Click += (_, _) => SendCommand();
        inputRow.Resize += (_, _) =>
        {
            inputHost.SetBounds(14, 12, Math.Max(120, inputRow.Width - 14 - 10 - send.Width - 14), 40);
            send.Location = new Point(inputRow.Width - 14 - send.Width, 12);
        };
        inputRow.Controls.Add(inputHost);
        inputRow.Controls.Add(send);

        layout.Controls.Add(topBar, 0, 0);
        layout.Controls.Add(consoleHost, 0, 1);
        layout.Controls.Add(inputRow, 0, 2);
        card.Controls.Add(layout);
        page.Controls.Add(card);
        _commandInput.KeyDown -= CommandInputKeyDown;
        _commandInput.KeyDown += CommandInputKeyDown;
        return page;
    }

    private Control BuildFilesPage()
    {
        if (_selectedProfile is null)
        {
            var emptyPage = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Background, Padding = new Padding(28, 16, 28, 24) };
            emptyPage.Controls.Add(BuildEmptyState("No server files yet", "Add a server first. Then you can browse its folder here."));
            return emptyPage;
        }

        var page = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Background, Padding = new Padding(28, 8, 28, 24) };
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = UiTheme.Background,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 16));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var leftPane = BuildFilePane("Server files", _selectedProfile.DirectoryPath);
        var downloadsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var rightPane = BuildFilePane("Downloads", downloadsPath);
        root.Controls.Add(leftPane, 0, 0);
        root.Controls.Add(rightPane, 2, 0);
        page.Controls.Add(root);
        return page;
    }

    private sealed record FileEntry(string PathName, bool IsDirectory, bool IsParent);

    private Control BuildFilePane(string title, string initialPath)
    {
        var listBackground = Color.FromArgb(20, 22, 29);
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            BorderColor = UiTheme.Border,
            CornerRadius = 14,
            ClipToRounded = true,
            BackdropColor = UiTheme.Background
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        var header = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Margin = Padding.Empty };
        header.Paint += (_, e) => TextRenderer.DrawText(e.Graphics, title, UiTheme.Bold105, new Rectangle(18, 0, header.Width - 150, header.Height), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        var backButton = new IconButton { IconKind = UiIcon.ArrowLeft, ContainerColor = UiTheme.Surface };
        var upButton = new IconButton { IconKind = UiIcon.ArrowUp, ContainerColor = UiTheme.Surface };
        var refreshButton = new IconButton { IconKind = UiIcon.Refresh, ContainerColor = UiTheme.Surface };
        header.Controls.AddRange(new Control[] { backButton, upButton, refreshButton });
        header.Resize += (_, _) =>
        {
            var y = (header.Height - 32) / 2;
            refreshButton.Location = new Point(header.Width - 14 - 32, y);
            upButton.Location = new Point(refreshButton.Left - 6 - 32, y);
            backButton.Location = new Point(upButton.Left - 6 - 32, y);
        };

        var pathRow = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Margin = Padding.Empty };
        var pathBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = UiTheme.Input,
            ForeColor = UiTheme.Text,
            Font = UiTheme.Regular95,
            Text = initialPath
        };
        var pathHost = new FieldHost(pathBox, UiTheme.Surface) { FillColor = UiTheme.Input, CornerRadius = 10 };
        pathRow.Resize += (_, _) => pathHost.SetBounds(14, 5, Math.Max(80, pathRow.Width - 28), 34);
        pathRow.Controls.Add(pathHost);

        var listWrap = new Panel { Dock = DockStyle.Fill, BackColor = listBackground, Margin = Padding.Empty, Padding = Padding.Empty };
        var headerStrip = new Panel { Dock = DockStyle.Top, Height = 30, BackColor = listBackground };
        var fileList = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            OwnerDraw = true,
            HeaderStyle = ColumnHeaderStyle.None,
            BorderStyle = BorderStyle.None,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false,
            BackColor = listBackground,
            ForeColor = UiTheme.TextSoft,
            Font = UiTheme.Regular9,
            TabStop = false
        };
        fileList.SmallImageList = new ImageList { ImageSize = new Size(1, 32) };
        fileList.Columns.Add("Name", 220);
        fileList.Columns.Add("Size", 70);
        fileList.Columns.Add("Type", 96);
        fileList.Columns.Add("Modified", 126);
        UiTheme.UseDarkScrollbars(fileList);
        void UpdateColumnWidths()
        {
            var nameWidth = Math.Max(120, fileList.ClientSize.Width - 70 - 96 - 126 - 4);
            fileList.Columns[0].Width = nameWidth;
            headerStrip.Invalidate();
        }
        fileList.Resize += (_, _) => UpdateColumnWidths();
        headerStrip.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.Clear(listBackground);
            string[] labels = { "NAME", "SIZE", "TYPE", "MODIFIED" };
            var x = 0;
            for (var i = 0; i < labels.Length && i < fileList.Columns.Count; i++)
            {
                var w = fileList.Columns[i].Width;
                TextRenderer.DrawText(g, labels[i], UiTheme.Bold8, new Rectangle(x + (i == 0 ? 38 : 8), 0, w - 12, headerStrip.Height - 1), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                x += w;
            }
            using var pen = new Pen(UiTheme.BorderSoft);
            g.DrawLine(pen, 0, headerStrip.Height - 1, headerStrip.Width, headerStrip.Height - 1);
        };

        fileList.DrawItem += (_, e) =>
        {
            if (e.Item is null) return;
            var isParent = e.Item.Tag is FileEntry { IsParent: true };
            var color = e.Item.Selected ? UiTheme.RowSelected : listBackground;
            using var brush = new SolidBrush(color);
            e.Graphics.FillRectangle(brush, new Rectangle(0, e.Bounds.Top, fileList.ClientSize.Width, e.Bounds.Height));
        };
        fileList.DrawSubItem += (_, e) =>
        {
            if (e.Item is null || e.SubItem is null) return;
            var g = e.Graphics;
            var entry = e.Item.Tag as FileEntry;
            var selected = e.Item.Selected;
            if (e.ColumnIndex == 0)
            {
                var iconRect = new RectangleF(e.Bounds.X + 12, e.Bounds.Y + (e.Bounds.Height - 16) / 2f, 16, 16);
                if (entry is { IsParent: true })
                {
                    UiIcons.Draw(g, iconRect, UiIcon.ArrowUp, UiTheme.Muted, 1.4f);
                }
                else if (entry is { IsDirectory: true })
                {
                    UiIcons.Draw(g, iconRect, UiIcon.Folder, selected ? Color.White : UiTheme.AccentBright, 1.5f);
                }
                else
                {
                    UiIcons.Draw(g, iconRect, UiIcon.File, selected ? Color.White : Color.FromArgb(126, 136, 160), 1.2f);
                }
                var textColor = selected ? Color.White : entry is { IsParent: true } ? UiTheme.Muted : UiTheme.Text;
                TextRenderer.DrawText(g, e.SubItem.Text, UiTheme.Regular9, new Rectangle(e.Bounds.X + 38, e.Bounds.Y, e.Bounds.Width - 42, e.Bounds.Height), textColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
            else
            {
                var textColor = selected ? Color.White : UiTheme.Muted;
                TextRenderer.DrawText(g, e.SubItem.Text, UiTheme.Regular9, new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height), textColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        };

        listWrap.Controls.Add(fileList);
        listWrap.Controls.Add(headerStrip);

        var statusBar = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Margin = Padding.Empty };
        statusBar.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.BorderSoft);
            e.Graphics.DrawLine(pen, 0, 0, statusBar.Width, 0);
        };
        var statusLabel = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Ready",
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Surface,
            Font = UiTheme.Small85,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(16, 0, 0, 0)
        };
        statusBar.Controls.Add(statusLabel);

        var history = new Stack<string>();
        var currentPath = initialPath;

        FileEntry? SelectedEntry()
        {
            if (fileList.SelectedItems.Count == 0) return null;
            return fileList.SelectedItems[0].Tag as FileEntry;
        }

        void RefreshPane(string path, bool pushHistory)
        {
            if (!Directory.Exists(path))
            {
                pathBox.Text = currentPath;
                statusLabel.Text = $"Folder not found: {path}";
                return;
            }

            if (pushHistory && !string.Equals(path, currentPath, StringComparison.OrdinalIgnoreCase))
            {
                history.Push(currentPath);
            }
            currentPath = path;
            pathBox.Text = path;
            var folderCount = 0;
            var fileCount = 0;
            long totalSize = 0;
            fileList.BeginUpdate();
            fileList.Items.Clear();
            try
            {
                var dirInfo = new DirectoryInfo(path);
                if (dirInfo.Parent is not null)
                {
                    var parentItem = new ListViewItem("..") { Tag = new FileEntry(dirInfo.Parent.FullName, true, true) };
                    parentItem.SubItems.Add(string.Empty);
                    parentItem.SubItems.Add(string.Empty);
                    parentItem.SubItems.Add(string.Empty);
                    fileList.Items.Add(parentItem);
                }
                try
                {
                    foreach (var dir in dirInfo.GetDirectories().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
                    {
                        var item = new ListViewItem(dir.Name) { Tag = new FileEntry(dir.FullName, true, false) };
                        item.SubItems.Add(string.Empty);
                        item.SubItems.Add("Folder");
                        item.SubItems.Add(dir.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                        fileList.Items.Add(item);
                        folderCount++;
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    statusLabel.Text = "Access denied for some folders";
                }
                try
                {
                    foreach (var file in dirInfo.GetFiles().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
                    {
                        var item = new ListViewItem(file.Name) { Tag = new FileEntry(file.FullName, false, false) };
                        item.SubItems.Add(FormatFileSize(file.Length));
                        var ext = file.Extension.TrimStart('.').ToUpperInvariant();
                        item.SubItems.Add(string.IsNullOrEmpty(ext) ? "File" : ext + " file");
                        item.SubItems.Add(file.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                        fileList.Items.Add(item);
                        fileCount++;
                        totalSize += file.Length;
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    statusLabel.Text = "Access denied for some files";
                }
                if (statusLabel.Text != "Access denied for some folders" && statusLabel.Text != "Access denied for some files")
                {
                    statusLabel.Text = $"{folderCount} folder{(folderCount == 1 ? string.Empty : "s")}   ·   {fileCount} file{(fileCount == 1 ? string.Empty : "s")}   ·   {FormatFileSize(totalSize)}";
                }
            }
            catch (Exception exception)
            {
                statusLabel.Text = $"Could not open folder: {exception.Message}";
            }
            finally
            {
                fileList.EndUpdate();
            }
        }

        backButton.Click += (_, _) =>
        {
            if (history.Count > 0) RefreshPane(history.Pop(), false);
            else statusLabel.Text = "No previous folder";
        };
        upButton.Click += (_, _) =>
        {
            var parent = Directory.GetParent(currentPath)?.FullName;
            if (parent is not null) RefreshPane(parent, true);
        };
        refreshButton.Click += (_, _) => RefreshPane(currentPath, false);
        pathBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                RefreshPane(pathBox.Text.Trim(), true);
            }
        };
        fileList.DoubleClick += (_, _) =>
        {
            var entry = SelectedEntry();
            if (entry is null) return;
            if (entry.IsDirectory)
            {
                RefreshPane(entry.PathName, true);
            }
            else if (File.Exists(entry.PathName))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(entry.PathName) { UseShellExecute = true });
                }
                catch (Exception exception)
                {
                    MessageBox.Show(this, $"Could not open the file:\n{exception.Message}", "Open failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        };
        fileList.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Delete) return;
            var entry = SelectedEntry();
            if (entry is null || entry.IsParent) return;
            e.Handled = true;
            var result = MessageBox.Show(this, $"Delete '{Path.GetFileName(entry.PathName)}'?", "Delete item", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result != DialogResult.Yes) return;
            try
            {
                if (entry.IsDirectory) Directory.Delete(entry.PathName, true);
                else File.Delete(entry.PathName);
                RefreshPane(currentPath, false);
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, $"Could not delete the item:\n{exception.Message}", "Delete failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(pathRow, 0, 1);
        layout.Controls.Add(listWrap, 0, 2);
        layout.Controls.Add(statusBar, 0, 3);
        card.Controls.Add(layout);
        card.Disposed += (_, _) => fileList.SmallImageList?.Dispose();
        RefreshPane(initialPath, false);
        UpdateColumnWidths();
        return card;
    }

    private static string FormatFileSize(long bytes) => bytes switch
    {
        >= 1_073_741_824 => $"{bytes / 1_073_741_824d:0.0} GB",
        >= 1_048_576 => $"{bytes / 1_048_576d:0.0} MB",
        >= 1024 => $"{bytes / 1024d:0.0} KB",
        _ => $"{bytes} B"
    };

    private Control BuildSettingsPage()
    {
        var page = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = UiTheme.Background,
            Padding = new Padding(28, 10, 28, 24)
        };
        if (_selectedProfile is null)
        {
            page.Controls.Add(BuildEmptyState("No server to configure", "Add a server first. Then its settings appear here."));
            return page;
        }

        var profile = _selectedProfile;
        var maxMemoryMb = MachineLimits.MaxServerMemoryMb;
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Background,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64f));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 504));

        var form = new CardPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            CornerRadius = 16,
            BackdropColor = UiTheme.Background,
            Margin = new Padding(0, 0, 9, 0)
        };
        var fields = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 9,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = new Padding(24, 20, 24, 16)
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 9; i++) fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var heading = new Panel { Dock = DockStyle.Fill, Height = 56, BackColor = UiTheme.Surface, Margin = new Padding(0, 0, 0, 8) };
        heading.Controls.Add(new Label { Text = "Server configuration", AutoSize = true, ForeColor = UiTheme.Text, Font = UiTheme.Bold13, BackColor = UiTheme.Surface, Location = new Point(0, 0) });
        heading.Controls.Add(new Label { Text = "These values apply the next time you start the server.", AutoSize = true, ForeColor = UiTheme.Muted, Font = UiTheme.Small85, BackColor = UiTheme.Surface, Location = new Point(1, 29) });

        var nameBox = new TextBox { Text = profile.Name };
        var nameHost = new FieldHost(nameBox, UiTheme.Surface) { FillColor = UiTheme.Input, Dock = DockStyle.Fill, Height = 40, Margin = new Padding(0, 0, 0, 14) };
        nameBox.Font = UiTheme.Regular95;

        var memoryBox = CreateNumericBox(profile.MemoryMb);
        var portBox = CreateNumericBox(profile.Port);
        var cpuBox = CreateNumericBox(profile.CpuLimitPercent);
        AttachNumericFilter(memoryBox);
        AttachNumericFilter(portBox);
        AttachNumericFilter(cpuBox);
        var memoryHost = new FieldHost(memoryBox, UiTheme.Surface) { FillColor = UiTheme.Input, Dock = DockStyle.Fill, Height = 40 };
        var portHost = new FieldHost(portBox, UiTheme.Surface) { FillColor = UiTheme.Input, Dock = DockStyle.Fill, Height = 40 };
        var cpuHost = new FieldHost(cpuBox, UiTheme.Surface) { FillColor = UiTheme.Input, Dock = DockStyle.Fill, Height = 40 };
        var twoCol = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 86,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0, 0, 0, 10),
            Padding = Padding.Empty
        };
        twoCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
        twoCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26f));
        twoCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34f));
        twoCol.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        twoCol.Controls.Add(StackedField($"MEMORY (MB)  ·  MAX {maxMemoryMb:N0}", memoryHost, new Padding(0, 0, 8, 0)), 0, 0);
        twoCol.Controls.Add(StackedField("SERVER PORT", portHost, new Padding(0, 0, 8, 0)), 1, 0);
        twoCol.Controls.Add(StackedField("CPU LIMIT (%)  ·  0 = OFF", cpuHost, Padding.Empty), 2, 0);

        var savedLabel = new Label
        {
            Text = string.Empty,
            AutoSize = true,
            ForeColor = UiTheme.Success,
            BackColor = UiTheme.Surface,
            Font = UiTheme.Bold9,
            Location = new Point(168, 11)
        };
        if (_settingsSavedMessage is not null)
        {
            savedLabel.ForeColor = UiTheme.Success;
            savedLabel.Text = _settingsSavedMessage;
            _settingsSavedMessage = null;
        }
        var javaBox = new TextBox { Text = JavaFor(profile) };
        javaBox.Font = UiTheme.Regular95;
        var javaHost = new FieldHost(javaBox, UiTheme.Surface) { FillColor = UiTheme.Input, Dock = DockStyle.Fill, Height = 40 };
        var detectJava = new PickerButton
        {
            Text = "Detect",
            Placeholder = "Detect",
            ContainerColor = UiTheme.Surface,
            FillColor = UiTheme.Input,
            Dock = DockStyle.Fill,
            Margin = new Padding(8, 0, 0, 0)
        };
        detectJava.Click += (_, _) =>
        {
            var runtimes = JavaLocator.FindAll();
            if (runtimes.Count == 0)
            {
                savedLabel.ForeColor = UiTheme.Danger;
                savedLabel.Text = "No Java runtime found on this PC";
                return;
            }
            var names = runtimes.Select(runtime => runtime.DisplayName).ToList();
            var current = runtimes.ToList().FindIndex(runtime => string.Equals(runtime.Path, javaBox.Text.Trim(), StringComparison.OrdinalIgnoreCase));
            detectJava.ShowMenu(names, current, index =>
            {
                if (index >= 0 && index < runtimes.Count)
                {
                    javaBox.Text = runtimes[index].Path;
                    savedLabel.ForeColor = UiTheme.Muted;
                    savedLabel.Text = "Java selected. Click Save changes.";
                }
            });
        };
        var browse = new ModernButton
        {
            Text = "Browse",
            IconKind = UiIcon.FolderOpen,
            Style = ButtonStyle.Secondary,
            Size = new Size(104, 40),
            ContainerColor = UiTheme.Surface,
            Margin = new Padding(8, 0, 0, 0)
        };
        browse.Click += (_, _) => BrowseJavaExecutable(javaBox);
        var javaRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 54,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        javaRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        javaRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        javaRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        javaRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        javaRow.Controls.Add(javaHost, 0, 0);
        javaRow.Controls.Add(detectJava, 1, 0);
        javaRow.Controls.Add(browse, 2, 0);

        var eulaToggle = new ToggleSwitch { Checked = profile.EulaAccepted, BackColor = UiTheme.Surface, Location = new Point(0, 6) };
        eulaToggle.AccessibleName = "Accept Minecraft EULA";
        var eulaLabel = new Label
        {
            Text = "I accept the Minecraft EULA",
            AutoSize = true,
            ForeColor = UiTheme.TextSoft,
            BackColor = UiTheme.Surface,
            Font = UiTheme.Regular95,
            Location = new Point(58, 9)
        };
        var eulaLink = new LinkLabel
        {
            Text = "Read EULA",
            AutoSize = true,
            LinkColor = UiTheme.AccentBright,
            ActiveLinkColor = UiTheme.Text,
            BackColor = UiTheme.Surface,
            Font = UiTheme.Regular95,
            Location = new Point(58 + 190, 9)
        };
        eulaLink.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("https://www.minecraft.net/eula") { UseShellExecute = true }); }
            catch { }
        };
        var eulaRow = new Panel { Dock = DockStyle.Fill, Height = 44, BackColor = UiTheme.Surface, Margin = new Padding(0, 0, 0, 10) };
        eulaRow.Controls.AddRange(new Control[] { eulaToggle, eulaLabel, eulaLink });

        var saveButton = new ModernButton
        {
            Text = "Save changes",
            IconKind = UiIcon.Check,
            Style = ButtonStyle.Primary,
            Size = new Size(156, 40),
            ContainerColor = UiTheme.Surface,
            Location = new Point(0, 0)
        };
        var saveRow = new Panel { Dock = DockStyle.Fill, Height = 44, BackColor = UiTheme.Surface, Margin = new Padding(0, 6, 0, 0) };
        saveRow.Controls.AddRange(new Control[] { saveButton, savedLabel });
        saveButton.Click += (_, _) => SaveSettings(profile, nameBox, memoryBox, portBox, cpuBox, javaBox, eulaToggle, savedLabel);

        var memoryHint = new Label
        {
            Text = $"Memory max {maxMemoryMb:N0} MB ({MachineLimits.MemoryCapPercent}% of {MachineLimits.TotalPhysicalMemoryMb:N0} MB RAM) · CPU: 100% = 1 vCPU ({MachineLimits.VirtualCores} vCPU here), 0 = no limit.",
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 24,
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Surface,
            Font = UiTheme.Small85,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 0, 4)
        };

        fields.Controls.Add(heading, 0, 0);
        fields.Controls.Add(CaptionLabel("SERVER NAME"), 0, 1);
        fields.Controls.Add(nameHost, 0, 2);
        fields.Controls.Add(twoCol, 0, 3);
        fields.Controls.Add(CaptionLabel("JAVA RUNTIME FOR THIS SERVER (PATH OR COMMAND)"), 0, 4);
        fields.Controls.Add(javaRow, 0, 5);
        fields.Controls.Add(eulaRow, 0, 6);
        fields.Controls.Add(memoryHint, 0, 7);
        fields.Controls.Add(saveRow, 0, 8);
        form.Controls.Add(fields);

        var right = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Background,
            Margin = new Padding(9, 0, 0, 0),
            Padding = Padding.Empty
        };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 302));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var info = new InfoCard
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 14),
            Title = "Server details",
            ContainerColor = UiTheme.Background,
            Rows = new List<(string Label, string Value)>
            {
                ("Software", string.IsNullOrWhiteSpace(profile.SoftwareName) ? "Local server" : profile.SoftwareName),
                ("Version", string.IsNullOrWhiteSpace(profile.SoftwareVersion) ? "—" : profile.SoftwareVersion),
                ("JAR file", string.IsNullOrWhiteSpace(profile.JarFileName) ? "—" : profile.JarFileName),
                ("Memory limit", $"{profile.MemoryMb:N0} MB"),
                ("RAM cap (65%)", $"{maxMemoryMb:N0} MB"),
                ("CPU limit", profile.CpuLimitPercent > 0 ? $"{profile.CpuLimitPercent}% ({profile.CpuLimitPercent / 100.0:0.##} vCPU)" : "No limit"),
                ("Server port", profile.Port.ToString()),
                ("Java runtime", JavaFor(profile)),
                ("EULA accepted", profile.EulaAccepted ? "Yes" : "No")
            }
        };
        right.Controls.Add(info, 0, 0);

        var danger = new CardPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            CornerRadius = 16,
            BackdropColor = UiTheme.Background,
            BorderColor = UiTheme.WithAlpha(UiTheme.Danger, 110),
            Margin = Padding.Empty
        };
        danger.Controls.Add(new Label
        {
            Text = "Danger zone",
            AutoSize = true,
            ForeColor = UiTheme.Danger,
            BackColor = UiTheme.Surface,
            Font = UiTheme.Bold11,
            Location = new Point(22, 18)
        });
        var dangerLabel = new Label
        {
            Text = $"Delete \u201c{profile.Name}\u201d from MineDock. This removes the server profile and deletes its folder, including worlds and configuration files. This cannot be undone.",
            AutoSize = false,
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Surface,
            Font = UiTheme.Regular9,
            Bounds = new Rectangle(22, 50, 300, 72)
        };
        var deleteButton = new ModernButton
        {
            Text = "Delete server",
            IconKind = UiIcon.Close,
            Style = ButtonStyle.Danger,
            Size = new Size(168, 40),
            ContainerColor = UiTheme.Surface
        };
        deleteButton.Click += (_, _) => DeleteServer(profile);
        danger.Controls.AddRange(new Control[] { dangerLabel, deleteButton });
        danger.Resize += (_, _) =>
        {
            dangerLabel.Width = Math.Max(120, danger.Width - 44);
            deleteButton.Location = new Point(22, Math.Max(126, danger.Height - 56));
        };
        right.Controls.Add(danger, 0, 1);

        root.Controls.Add(form, 0, 0);
        root.Controls.Add(right, 1, 0);
        page.Controls.Add(root);
        return page;
    }

    private static Label CaptionLabel(string text) => new()
    {
        Text = text,
        AutoSize = false,
        Height = 22,
        Dock = DockStyle.Fill,
        ForeColor = UiTheme.Muted,
        BackColor = UiTheme.Surface,
        Font = UiTheme.Bold85,
        TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(0, 0, 0, 6)
    };

    private static TableLayoutPanel StackedField(string caption, Control field, Padding margin)
    {
        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = margin,
            Padding = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var label = CaptionLabel(caption);
        label.Margin = Padding.Empty;
        stack.Controls.Add(label, 0, 0);
        stack.Controls.Add(field, 0, 1);
        return stack;
    }

    private static TextBox CreateNumericBox(int value) => new()
    {
        Text = value.ToString(),
        MaxLength = 6,
        Font = UiTheme.Regular95,
        ShortcutsEnabled = true
    };

    private static void AttachNumericFilter(TextBox box)
    {
        box.KeyPress += (_, e) =>
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
        };
    }

    private static bool TryParseRange(string text, int min, int max, out int value)
    {
        if (int.TryParse(text.Trim(), out value) && value >= min && value <= max) return true;
        value = 0;
        return false;
    }

    private void RefreshPicker()
    {
        var selectedId = _selectedProfile?.Id;
        var index = _profiles.FindIndex(profile => profile.Id == selectedId);
        if (index < 0 && _profiles.Count > 0) index = 0;
        _selectedProfile = index >= 0 ? _profiles[index] : null;
        _serverPicker.Text = _selectedProfile?.Name ?? "No servers";
        _serverPicker.Enabled = _profiles.Count > 0;
        _serverPicker.Invalidate();
    }

    private void ShowServerMenu()
    {
        if (_profiles.Count == 0)
        {
            _serverPicker.ShowMenu(new[] { "No servers yet" }, -1, _ => { });
            return;
        }
        var names = _profiles.Select(profile => profile.Name).ToList();
        var selectedIndex = _profiles.FindIndex(profile => profile.Id == _selectedProfile?.Id);
        _serverPicker.ShowMenu(names, selectedIndex, index =>
        {
            if (index < 0 || index >= _profiles.Count) return;
            SelectProfile(_profiles[index]);
        });
    }

    private void SelectProfile(MinecraftServerProfile profile)
    {
        if (_controller.IsRunning && profile.Id != _selectedProfile?.Id)
        {
            MessageBox.Show(this, "Stop the current server before selecting another profile.", "Server is running", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _selectedProfile = profile;
        _serverPicker.Text = profile.Name;
        ShowPage("Dashboard");
    }

    private void AddServer()
    {
        using var dialog = new AddServerDialog(_store.ServersDirectory);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var profile = dialog.PreparedProfile;
        try
        {
            _profiles.Add(profile);
            _store.Save(_profiles);
            _selectedProfile = profile;
            RefreshPicker();
            ShowPage("Dashboard");
        }
        catch (Exception exception)
        {
            _profiles.Remove(profile);
            if (Directory.Exists(profile.DirectoryPath))
            {
                try { Directory.Delete(profile.DirectoryPath, recursive: true); }
                catch { }
            }
            MessageBox.Show(this, $"Could not create the server profile:\n{exception.Message}", "Add server failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SaveSettings(MinecraftServerProfile profile, TextBox name, TextBox memory, TextBox port, TextBox cpu, TextBox java, ToggleSwitch eula, Label savedLabel)
    {
        if (!TryParseRange(memory.Text, 512, MachineLimits.MaxServerMemoryMb, out var memoryMb))
        {
            savedLabel.ForeColor = UiTheme.Danger;
            savedLabel.Text = $"Memory must be 512 to {MachineLimits.MaxServerMemoryMb:N0} MB";
            return;
        }
        if (!TryParseRange(port.Text, 1, 65535, out var portNumber))
        {
            savedLabel.ForeColor = UiTheme.Danger;
            savedLabel.Text = "Port must be 1 to 65535";
            return;
        }
        if (!TryParseRange(cpu.Text, 0, MachineLimits.MaxCpuLimitPercent, out var cpuLimit))
        {
            savedLabel.ForeColor = UiTheme.Danger;
            savedLabel.Text = $"CPU limit must be 0 to {MachineLimits.MaxCpuLimitPercent}%";
            return;
        }

        var oldName = profile.Name;
        profile.Name = string.IsNullOrWhiteSpace(name.Text) ? oldName : name.Text.Trim();
        profile.MemoryMb = memoryMb;
        profile.Port = portNumber;
        profile.CpuLimitPercent = cpuLimit;
        profile.EulaAccepted = eula.Checked;
        profile.JavaPath = string.IsNullOrWhiteSpace(java.Text) ? string.Empty : java.Text.Trim();
        try
        {
            _store.Save(_profiles);
            _selectedProfile = profile;
            RefreshPicker();
            savedLabel.ForeColor = UiTheme.Success;
            savedLabel.Text = "Changes saved";
            _settingsSavedMessage = "Changes saved";
            ShowPage("Settings");
            RefreshServerStatus();
        }
        catch (Exception exception)
        {
            savedLabel.ForeColor = UiTheme.Danger;
            savedLabel.Text = "Save failed";
            MessageBox.Show(this, $"Could not save settings:\n{exception.Message}", "Save failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private string JavaFor(MinecraftServerProfile profile) =>
        string.IsNullOrWhiteSpace(profile.JavaPath) ? _javaExecutable : profile.JavaPath;

    private void DeleteServer(MinecraftServerProfile profile)
    {
        if (_controller.IsRunning && profile.Id == _selectedProfile?.Id)
        {
            MessageBox.Show(this, "Stop the server before you delete it.", "Server is running", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var answer = MessageBox.Show(
            this,
            $"Delete the server \u201c{profile.Name}\u201d?\n\nThis removes the profile from MineDock and deletes this folder with all its files:\n{profile.DirectoryPath}\n\nThis cannot be undone.",
            "Delete server",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes) return;

        _profiles.Remove(profile);
        try
        {
            _store.Save(_profiles);
        }
        catch (Exception exception)
        {
            _profiles.Add(profile);
            MessageBox.Show(this, $"Could not delete the server profile:\n{exception.Message}", "Delete failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (!string.IsNullOrWhiteSpace(profile.DirectoryPath) && Directory.Exists(profile.DirectoryPath))
        {
            try
            {
                Directory.Delete(profile.DirectoryPath, recursive: true);
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, $"The profile was removed, but the server folder could not be deleted:\n{exception.Message}", "Folder not deleted", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        if (_selectedProfile?.Id == profile.Id)
        {
            _selectedProfile = null;
        }
        RefreshPicker();
        ShowPage("Dashboard");
    }

    private string JavaPreferencePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MineDock", "java-path.txt");

    private void LoadJavaPreference()
    {
        try
        {
            if (!File.Exists(JavaPreferencePath)) return;
            var savedPath = File.ReadAllText(JavaPreferencePath).Trim();
            if (!string.IsNullOrEmpty(savedPath)) _javaExecutable = savedPath;
        }
        catch (IOException)
        {
        }
    }

    private void BrowseJavaExecutable(TextBox java)
    {
        using var dialog = new OpenFileDialog { Filter = "Java executable (java.exe)|java.exe|All files (*.*)|*.*", CheckFileExists = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) java.Text = dialog.FileName;
    }

    private Control BuildPlayitPage()
    {
        _playitHero = null;
        _playitKeyBox = null;
        var page = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = UiTheme.Background,
            Padding = new Padding(28, 14, 28, 24)
        };
        UiTheme.UseDarkScrollbars(page);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = UiTheme.Background,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var linked = _playitSecret is not null;
        var running = _playitAgent.IsRunning;
        var statusText = !linked ? "Not linked" : running ? "Agent running" : "Agent stopped";
        var statusColor = !linked ? UiTheme.Muted : running ? UiTheme.Success : UiTheme.Warning;
        var agentError = linked && !running && _playitClaimCts is null ? _playitAgent.ReadLastLogError() : null;

        var hero = new CardPanel
        {
            Dock = DockStyle.Fill,
            Height = 164,
            BackColor = HeroCard.FillColor,
            CornerRadius = 18,
            BorderColor = Color.FromArgb(58, 62, 92),
            BackdropColor = UiTheme.Background,
            Margin = new Padding(0, 0, 0, 14)
        };
        _playitHero = hero;
        hero.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var glow = new SolidBrush(UiTheme.WithAlpha(UiTheme.Accent, 26))) g.FillEllipse(glow, hero.Width - 230, -140, 330, 330);
            using (var glow = new SolidBrush(UiTheme.WithAlpha(UiTheme.Cyan, 16))) g.FillEllipse(glow, hero.Width - 120, 44, 210, 210);
            var titleSize = TextRenderer.MeasureText(g, "Playit.gg tunnel", UiTheme.Bold19, new Size(400, 40), TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "Playit.gg tunnel", UiTheme.Bold19, new Rectangle(28, 16, 420, 40), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            var pillWidth = TextRenderer.MeasureText(g, statusText, UiTheme.Bold85, new Size(240, 26), TextFormatFlags.NoPrefix).Width + 38;
            var pillX = 28 + titleSize.Width + 14;
            if (pillX + pillWidth < hero.Width - 20)
            {
                using (var pill = UiTheme.Rounded(new RectangleF(pillX, 23, pillWidth, 26), 13))
                using (var pillBrush = new SolidBrush(UiTheme.WithAlpha(statusColor, 42))) g.FillPath(pillBrush, pill);
                using (var dot = new SolidBrush(statusColor)) g.FillEllipse(dot, pillX + 12, 32, 8, 8);
                TextRenderer.DrawText(g, statusText, UiTheme.Bold85, new Rectangle((int)pillX + 26, 23, pillWidth, 26), statusColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            var busy = _playitBusy && !string.IsNullOrEmpty(_playitBusyText);
            var hasMessage = !string.IsNullOrEmpty(_playitMessage);
            var description = busy ? _playitBusyText : hasMessage ? _playitMessage! : agentError is not null ? "Last agent error: " + agentError : "Let friends join from anywhere. No port forwarding and no router setup.";
            var descriptionColor = busy ? UiTheme.AccentBright : hasMessage ? _playitMessageColor : agentError is not null ? UiTheme.Danger : Color.FromArgb(178, 186, 210);
            TextRenderer.DrawText(g, description, UiTheme.Regular95, new Rectangle(28, 58, Math.Max(120, hero.Width - 340), 22), descriptionColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        };

        var heroButtons = new List<Control>();
        var primary = new ModernButton { ContainerColor = HeroCard.FillColor, Enabled = !_playitBusy && _playitClaimCts is null };
        if (!linked)
        {
            primary.Text = "Link playit.gg account";
            primary.IconKind = UiIcon.Globe;
            primary.Style = ButtonStyle.Primary;
            primary.Size = new Size(206, 40);
            primary.Click += async (_, _) => await LinkPlayitAccountAsync();
        }
        else if (running)
        {
            primary.Text = "Stop agent";
            primary.IconKind = UiIcon.Stop;
            primary.Style = ButtonStyle.Secondary;
            primary.Size = new Size(134, 40);
            primary.Click += (_, _) => StopPlayitAgent();
        }
        else
        {
            primary.Text = "Start agent";
            primary.IconKind = UiIcon.Play;
            primary.Style = ButtonStyle.Primary;
            primary.Size = new Size(140, 40);
            primary.Click += async (_, _) => await StartPlayitAgentAsync();
        }
        heroButtons.Add(primary);
        var siteButton = new ModernButton { Text = "Open playit.gg", Style = ButtonStyle.Ghost, Size = new Size(140, 40), ContainerColor = HeroCard.FillColor };
        siteButton.Click += (_, _) => OpenExternalUrl("https://playit.gg/account/agents");
        heroButtons.Add(siteButton);
        if (linked)
        {
            var unlinkButton = new ModernButton { Text = "Unlink", Style = ButtonStyle.Ghost, Size = new Size(92, 40), ContainerColor = HeroCard.FillColor, Enabled = !_playitBusy };
            unlinkButton.Click += async (_, _) => await UnlinkPlayitAsync();
            heroButtons.Add(unlinkButton);
        }
        if (_playitClaimCts is not null)
        {
            var cancelButton = new ModernButton { Text = "Cancel link", Style = ButtonStyle.Ghost, Size = new Size(116, 40), ContainerColor = HeroCard.FillColor };
            cancelButton.Click += (_, _) => CancelPlayitClaim();
            heroButtons.Add(cancelButton);
        }
        hero.Controls.AddRange(heroButtons.ToArray());
        hero.Resize += (_, _) =>
        {
            var x = 28;
            var y = hero.Height - 18 - 40;
            foreach (var button in heroButtons)
            {
                button.Location = new Point(x, y);
                x += button.Width + 10;
            }
        };
        root.Controls.Add(hero, 0, 0);

        root.Controls.Add(linked ? BuildPlayitTunnelsCard() : BuildPlayitConnectCard(), 0, 1);

        var footer = new Label
        {
            Text = "playit.gg is a third-party service. Game traffic goes through the playit.gg network to your PC.",
            AutoSize = false,
            Height = 24,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Background,
            Font = UiTheme.Small85,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(2, 10, 0, 0)
        };
        root.Controls.Add(footer, 0, 2);
        page.Controls.Add(root);
        return page;
    }

    private Control BuildPlayitConnectCard()
    {
        var claimPending = _playitClaimLink is not null;
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Height = claimPending ? 360 : 272,
            BackColor = UiTheme.Surface,
            CornerRadius = 16,
            BorderColor = UiTheme.BorderSoft,
            BackdropColor = UiTheme.Background,
            Margin = Padding.Empty
        };
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = claimPending ? 6 : 5,
            BackColor = UiTheme.Surface,
            Padding = new Padding(24, 20, 24, 12),
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var row = 0;

        var heading = new Panel { Dock = DockStyle.Fill, Height = 52, BackColor = UiTheme.Surface, Margin = new Padding(0, 0, 0, 6) };
        heading.Controls.Add(new Label { Text = "Connect your playit.gg account", AutoSize = true, Font = UiTheme.Bold13, ForeColor = UiTheme.Text, BackColor = UiTheme.Surface, Location = new Point(0, 0) });
        heading.Controls.Add(new Label { Text = "playit.gg is a free service that gives your server a public address.", AutoSize = true, Font = UiTheme.Regular95, ForeColor = UiTheme.Muted, BackColor = UiTheme.Surface, Location = new Point(1, 25) });
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(heading, 0, row++);

        var steps = new Label
        {
            Dock = DockStyle.Fill,
            Height = 70,
            Text = "1. Click Link playit.gg account. MineDock opens playit.gg in your browser.\n2. Sign in or create a free playit.gg account.\n3. Approve the computer. MineDock saves the key and starts the agent by itself.",
            Font = UiTheme.Regular95,
            ForeColor = UiTheme.TextSoft,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0, 0, 0, 6)
        };
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(steps, 0, row++);

        if (claimPending)
        {
            var claimFill = Color.FromArgb(34, 38, 52);
            var claimPanel = new CardPanel { Dock = DockStyle.Fill, Height = 78, BackColor = claimFill, CornerRadius = 12, BorderColor = UiTheme.BorderSoft, BackdropColor = UiTheme.Surface, Margin = new Padding(0, 0, 0, 10) };
            var linkLabel = new Label { AutoSize = false, Text = "Link: " + _playitClaimLink, Font = UiTheme.Regular95, ForeColor = UiTheme.AccentBright, BackColor = claimFill, Location = new Point(14, 10), Height = 22, AutoEllipsis = true };
            var statusLabel = new Label { AutoSize = false, Text = _playitClaimStatus ?? string.Empty, Font = UiTheme.Regular9, ForeColor = UiTheme.Muted, BackColor = claimFill, Location = new Point(14, 38), Height = 22, AutoEllipsis = true };
            var openAgain = new ModernButton { Text = "Open link", Style = ButtonStyle.Secondary, Size = new Size(108, 34), ContainerColor = claimFill };
            openAgain.Click += (_, _) => OpenExternalUrl(_playitClaimLink ?? string.Empty);
            var copyLink = new ModernButton { Text = "Copy link", Style = ButtonStyle.Ghost, Size = new Size(98, 34), ContainerColor = claimFill };
            copyLink.Click += (_, _) => CopyToClipboard(_playitClaimLink, "Claim link copied.");
            claimPanel.Controls.AddRange(new Control[] { linkLabel, statusLabel, openAgain, copyLink });
            claimPanel.Resize += (_, _) =>
            {
                var labelWidth = Math.Max(80, claimPanel.Width - 252);
                linkLabel.Width = labelWidth;
                statusLabel.Width = labelWidth;
                copyLink.Location = new Point(claimPanel.Width - 14 - copyLink.Width, 22);
                openAgain.Location = new Point(copyLink.Left - 8 - openAgain.Width, 22);
            };
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.Controls.Add(claimPanel, 0, row++);
        }

        var caption = new Label
        {
            Dock = DockStyle.Fill,
            Height = 24,
            Text = "ALREADY HAVE AN AGENT SECRET KEY?",
            Font = UiTheme.Bold85,
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Surface,
            Margin = new Padding(1, 2, 0, 2)
        };
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(caption, 0, row++);

        var keyBox = new TextBox
        {
            Font = UiTheme.Regular95,
            PlaceholderText = "Paste your 64-character agent secret key",
            MaxLength = 200
        };
        _playitKeyBox = keyBox;
        var keyRow = new TableLayoutPanel { Dock = DockStyle.Fill, Height = 42, ColumnCount = 2, RowCount = 1, BackColor = UiTheme.Surface, Margin = new Padding(0, 0, 0, 6), Padding = Padding.Empty };
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
        keyRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var keyHost = new FieldHost(keyBox, UiTheme.Surface) { Dock = DockStyle.Fill, Height = 40, FillColor = UiTheme.Input, CornerRadius = 10, Margin = new Padding(0, 0, 10, 0) };
        var saveKey = new ModernButton { Text = "Save key", Style = ButtonStyle.Secondary, Size = new Size(104, 40), ContainerColor = UiTheme.Surface, Dock = DockStyle.Fill };
        saveKey.Click += async (_, _) => await SavePlayitKeyAsync(keyBox.Text);
        keyBox.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SavePlayitKeyAsync(keyBox.Text);
            }
        };
        keyRow.Controls.Add(keyHost, 0, 0);
        keyRow.Controls.Add(saveKey, 1, 0);
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(keyRow, 0, row++);

        var hint = new Label
        {
            Dock = DockStyle.Fill,
            Height = 22,
            Text = "The key stays on this PC, in your MineDock folder.",
            Font = UiTheme.Small85,
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(hint, 0, row);
        card.Controls.Add(content);
        return card;
    }

    private Control BuildPlayitTunnelsCard()
    {
        var profile = _selectedProfile;
        var currentTunnel = profile is not null ? FindTunnelForPort(profile.Port) : null;
        var otherTunnels = profile is not null
            ? _playitTunnels.Where(t => t.LocalPort != profile.Port).OrderBy(t => t.LocalPort ?? 0).ToList()
            : _playitTunnels.OrderBy(t => t.LocalPort ?? 0).ToList();
        var rowCount = (profile is not null ? 1 : 0) + otherTunnels.Count;
        var cardHeight = 20 + 54 + rowCount * 100 + (otherTunnels.Count > 0 ? 26 : 0) + 30 + 14;
        if (rowCount == 0) cardHeight += 34;

        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Height = cardHeight,
            BackColor = UiTheme.Surface,
            CornerRadius = 16,
            BorderColor = UiTheme.BorderSoft,
            BackdropColor = UiTheme.Background,
            Margin = Padding.Empty
        };
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            BackColor = UiTheme.Surface,
            Padding = new Padding(24, 20, 24, 12),
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var rowIndex = 0;

        var heading = new Panel { Dock = DockStyle.Fill, Height = 48, BackColor = UiTheme.Surface, Margin = new Padding(0, 0, 0, 6) };
        heading.Controls.Add(new Label { Text = "Public addresses", AutoSize = true, Font = UiTheme.Bold13, ForeColor = UiTheme.Text, BackColor = UiTheme.Surface, Location = new Point(0, 0) });
        heading.Controls.Add(new Label { Text = "A tunnel gives one local port a public playit.gg address.", AutoSize = true, Font = UiTheme.Regular95, ForeColor = UiTheme.Muted, BackColor = UiTheme.Surface, Location = new Point(1, 25) });
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(heading, 0, rowIndex++);

        if (profile is not null)
        {
            var tunnel = currentTunnel;
            var address = tunnel is null ? null : AddressFor(tunnel);
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.Controls.Add(BuildTunnelRow(profile.Name, $"localhost:{profile.Port}  ·  Your selected server", address, tunnel, tunnel is not null && !string.IsNullOrWhiteSpace(address) ? () => CopyToClipboard(address, "Public address copied: " + address) : null, tunnel is not null ? () => _ = RemovePlayitTunnelAsync(tunnel) : null, tunnel is null ? () => _ = CreatePlayitTunnelAsync(profile) : null), 0, rowIndex++);
        }

        if (otherTunnels.Count > 0)
        {
            var otherCaption = new Label
            {
                Dock = DockStyle.Fill,
                Height = 24,
                Text = "OTHER TUNNELS",
                Font = UiTheme.Bold85,
                ForeColor = UiTheme.Muted,
                BackColor = UiTheme.Surface,
                Margin = new Padding(1, 4, 0, 2)
            };
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.Controls.Add(otherCaption, 0, rowIndex++);
            foreach (var tunnel in otherTunnels)
            {
                var captured = tunnel;
                var address = AddressFor(captured);
                content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                content.Controls.Add(BuildTunnelRow(captured.Name, $"localhost:{captured.LocalPort?.ToString() ?? "?"}  ·  Other tunnel", address, captured, !string.IsNullOrWhiteSpace(address) ? () => CopyToClipboard(address, "Public address copied: " + address) : null, () => _ = RemovePlayitTunnelAsync(captured), null), 0, rowIndex++);
            }
        }

        if (rowCount == 0)
        {
            var empty = new Label
            {
                Dock = DockStyle.Fill,
                Height = 30,
                Text = "Add a server first. Then come back here to create a tunnel for its port.",
                Font = UiTheme.Regular95,
                ForeColor = UiTheme.Muted,
                BackColor = UiTheme.Surface,
                Margin = new Padding(1, 2, 0, 6)
            };
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.Controls.Add(empty, 0, rowIndex++);
        }

        var footer = new Label
        {
            Dock = DockStyle.Fill,
            Height = 24,
            Text = "Keep the agent running and start your server so friends can join.",
            Font = UiTheme.Small85,
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0, 2, 0, 0)
        };
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(footer, 0, rowIndex);
        card.Controls.Add(content);
        return card;
    }

    private Control BuildTunnelRow(string title, string subtitle, string? address, PlayitTunnel? tunnel, Action? copy, Action? remove, Action? create)
    {
        var fill = Color.FromArgb(39, 43, 56);
        var hasTunnel = tunnel is not null;
        var hasAddress = !string.IsNullOrWhiteSpace(address);
        var disabled = tunnel?.DisabledReason;
        var row = new CardPanel
        {
            Dock = DockStyle.Fill,
            Height = 88,
            BackColor = fill,
            CornerRadius = 12,
            BorderColor = UiTheme.BorderSoft,
            BackdropColor = UiTheme.Surface,
            Margin = new Padding(0, 0, 0, 12)
        };
        row.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var textWidth = Math.Max(80, row.Width - 250);
            TextRenderer.DrawText(g, title, UiTheme.Bold105, new Rectangle(18, 12, textWidth, 24), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, subtitle, UiTheme.Small85, new Rectangle(18, 36, textWidth, 18), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            var addressText = !hasTunnel ? "No tunnel for this port yet" : !string.IsNullOrWhiteSpace(disabled) ? "Disabled on playit.gg: " + disabled : hasAddress ? address! : "Tunnel created. Waiting for the public address…";
            var addressColor = !hasTunnel ? UiTheme.Muted : !string.IsNullOrWhiteSpace(disabled) ? UiTheme.Danger : hasAddress ? UiTheme.AccentBright : UiTheme.Warning;
            TextRenderer.DrawText(g, addressText, hasAddress ? UiTheme.Mono10 : UiTheme.Regular9, new Rectangle(18, 56, textWidth, 22), addressColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        };

        var buttons = new List<Control>();
        if (hasTunnel)
        {
            if (hasAddress && copy is not null)
            {
                var copyButton = new ModernButton { Text = "Copy", IconKind = UiIcon.Copy, Style = ButtonStyle.Secondary, Size = new Size(92, 36), ContainerColor = fill };
                copyButton.Click += (_, _) => copy();
                buttons.Add(copyButton);
            }
            if (remove is not null)
            {
                var removeButton = new ModernButton { Text = "Remove", Style = ButtonStyle.Ghost, Size = new Size(96, 36), ContainerColor = fill };
                removeButton.Click += (_, _) => remove();
                buttons.Add(removeButton);
            }
        }
        else if (create is not null)
        {
            var createButton = new ModernButton { Text = "Create tunnel", IconKind = UiIcon.Plus, Style = ButtonStyle.Primary, Size = new Size(150, 36), ContainerColor = fill, Enabled = !_playitBusy };
            createButton.Click += (_, _) => create();
            buttons.Add(createButton);
        }
        if (buttons.Count > 0)
        {
            row.Controls.AddRange(buttons.ToArray());
            row.Resize += (_, _) =>
            {
                var x = row.Width - 16;
                foreach (var button in buttons)
                {
                    x -= button.Width;
                    button.Location = new Point(x, (row.Height - button.Height) / 2);
                    x -= 8;
                }
            };
        }
        return row;
    }

    private void StartButtonClick(object? sender, EventArgs e)
    {
        if (_selectedProfile is null) return;
        try
        {
            if (!_selectedProfile.EulaAccepted)
            {
                MessageBox.Show(this, "Open Settings and accept the Minecraft EULA before starting this server.", "EULA acceptance required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _playersText = "0 online";
            AppendConsoleLine($"[{DateTime.Now:T}] Starting server...");
            _controller.Start(_selectedProfile, JavaFor(_selectedProfile));
            ShowPage("Console");
            RefreshServerStatus();
        }
        catch (Exception exception)
        {
            AppendConsoleLine($"[{DateTime.Now:T}] ERROR: {exception.Message}");
            MessageBox.Show(this, $"Could not start the server:\n{exception.Message}\n\nCheck that Java is installed and the server JAR is valid.", "Start failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            RefreshServerStatus();
        }
    }

    private async void StopButtonClick(object? sender, EventArgs e)
    {
        await StopServerWithFeedbackAsync();
    }

    private async void RestartButtonClick(object? sender, EventArgs e)
    {
        if (_selectedProfile is null) return;
        try
        {
            _restartButton.Enabled = false;
            await _controller.StopAsync();
            _playersText = "0 online";
            _controller.Start(_selectedProfile, JavaFor(_selectedProfile));
            ShowPage("Console");
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Could not restart the server:\n{exception.Message}", "Restart failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            RefreshServerStatus();
        }
    }

    private async Task StopServerWithFeedbackAsync()
    {
        try
        {
            _stopButton.Enabled = false;
            _restartButton.Enabled = false;
            AppendConsoleLine($"[{DateTime.Now:T}] Sending stop command...");
            await _controller.StopAsync();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Could not stop the server cleanly:\n{exception.Message}", "Stop failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            RefreshServerStatus();
        }
    }

    private void CommandInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            SendCommand();
        }
    }

    private void SendCommand()
    {
        var command = _commandInput.Text.Trim();
        if (string.IsNullOrEmpty(command)) return;
        try
        {
            _controller.SendCommand(command);
            AppendConsoleLine($"> {command}");
            _commandInput.Clear();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Command failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void HandleServerOutput(string line)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(() => HandleServerOutputOnUiThread(line));
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void HandleServerOutputOnUiThread(string line)
    {
        if (IsDisposed) return;
        AppendConsoleLine(line);
        var match = PlayerRegex.Match(line);
        if (match.Success)
        {
            _playersText = $"{match.Groups[1].Value} / {match.Groups[2].Value}";
            if (_playersCard is not null) _playersCard.Value = _playersText;
        }
    }

    private void HandleServerStateChanged()
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke((Action)RefreshServerStatus);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void RefreshServerStatus()
    {
        if (IsDisposed) return;
        var running = _controller.IsRunning;
        var statusColor = running ? UiTheme.Success : UiTheme.Warning;
        if (_statusCard is not null)
        {
            _statusCard.Value = running ? "Online" : "Offline";
            _statusCard.AccentColor = statusColor;
            _statusCard.SubText = running ? $"Process {_controller.ProcessId}" : "Server stopped";
        }
        if (_playersCard is not null)
        {
            _playersCard.Value = running ? _playersText : "0 online";
            _playersCard.SubText = running ? "Players online" : "No players";
        }
        if (_memoryCard is not null)
        {
            _memoryCard.Value = running ? $"{_controller.MemoryBytes / 1048576d:0} MB" : "—";
            _memoryCard.SubText = _selectedProfile is not null ? $"Limit {_selectedProfile.MemoryMb:N0} MB" : "Not running";
        }
        if (_cpuCard is not null)
        {
            _cpuCard.Value = running ? $"{_controller.CpuPercent:0}%" : "—";
            _cpuCard.SubText = CpuLimitText(_selectedProfile?.CpuLimitPercent ?? 0);
        }
        if (_uptimeCard is not null)
        {
            _uptimeCard.Value = running ? FormatUptime(_controller.Uptime) : "—";
            _uptimeCard.SubText = running ? "Since last start" : "Not running";
        }
        if (_sidebarStatus is not null)
        {
            _sidebarStatus.StatusText = running ? "Server online" : _selectedProfile is null ? "No server selected" : "Server offline";
            _sidebarStatus.Detail = _selectedProfile?.Name ?? "Add a server to begin";
            _sidebarStatus.StatusColor = statusColor;
        }
        if (_consoleTopBar is { IsDisposed: false }) _consoleTopBar.Invalidate();
        _startButton.Enabled = !running && _selectedProfile is not null;
        _stopButton.Enabled = running;
        _restartButton.Enabled = running;
    }

    private static string CpuLimitText(int cpuLimitPercent) =>
        cpuLimitPercent > 0 ? $"Limit {cpuLimitPercent}% ({cpuLimitPercent / 100.0:0.##} vCPU)" : "100% = 1 vCPU";

    private static string FormatUptime(TimeSpan uptime)
    {
        if (uptime.TotalDays >= 1) return $"{(int)uptime.TotalDays}d {uptime.Hours:00}:{uptime.Minutes:00}";
        return $"{uptime.Hours:00}:{uptime.Minutes:00}:{uptime.Seconds:00}";
    }

    private void AppendConsoleLine(string line)
    {
        if (_console.IsDisposed) return;
        var color = _console.ForeColor;
        if (line.Contains("ERROR", StringComparison.OrdinalIgnoreCase) || line.Contains("SEVERE", StringComparison.OrdinalIgnoreCase) || line.Contains("Exception", StringComparison.Ordinal)) color = UiTheme.Danger;
        else if (line.Contains("WARN", StringComparison.OrdinalIgnoreCase)) color = UiTheme.Warning;
        else if (line.Contains("Done (", StringComparison.Ordinal)) color = UiTheme.Success;
        else if (line.StartsWith("> ", StringComparison.Ordinal)) color = UiTheme.AccentBright;
        var start = _console.TextLength;
        _console.AppendText(line + Environment.NewLine);
        _console.Select(start, line.Length);
        _console.SelectionColor = color;
        _console.Select(_console.TextLength, 0);
        _console.SelectionColor = _console.ForeColor;
        _console.ScrollToCaret();
    }

    private void OpenServerFolder()
    {
        if (_selectedProfile is null) return;
        try
        {
            Directory.CreateDirectory(_selectedProfile.DirectoryPath);
            Process.Start(new ProcessStartInfo("explorer.exe", _selectedProfile.DirectoryPath) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Could not open the server folder:\n{exception.Message}", "Open folder failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ReloadPlayitPage()
    {
        if (IsDisposed) return;
        if (_currentPage == "Playit.gg") ShowPage("Playit.gg");
    }

    private async Task LinkPlayitAccountAsync()
    {
        if (_playitBusy || _playitClaimCts is not null) return;
        var cts = new CancellationTokenSource();
        _playitClaimCts = cts;
        var code = PlayitApiClient.NewClaimCode();
        _playitClaimCode = code;
        _playitClaimLink = "https://playit.gg/claim/" + code;
        _playitClaimStatus = "Waiting for you to open the link…";
        _playitMessage = null;
        OpenExternalUrl(_playitClaimLink);
        ReloadPlayitPage();
        try
        {
            while (true)
            {
                cts.Token.ThrowIfCancellationRequested();
                var status = await _playitApi.StartClaimAsync(code, cts.Token);
                if (status == "UserAccepted") break;
                if (status == "UserRejected") throw new PlayitApiException("UserRejected", "The request was rejected on playit.gg.");
                var next = status == "WaitingForUser" ? "Link is open. Approve the computer in your browser." : "Waiting for you to open the link…";
                if (next != _playitClaimStatus)
                {
                    _playitClaimStatus = next;
                    ReloadPlayitPage();
                }
                await Task.Delay(2000, cts.Token);
            }
            _playitClaimStatus = "Approved. Finishing the setup…";
            ReloadPlayitPage();
            string? secret = null;
            for (var attempt = 0; attempt < 20 && string.IsNullOrEmpty(secret); attempt++)
            {
                secret = await _playitApi.TryExchangeClaimAsync(code, cts.Token);
                if (string.IsNullOrEmpty(secret)) await Task.Delay(1500, cts.Token);
            }
            if (string.IsNullOrEmpty(secret)) throw new PlayitApiException("ExchangeTimeout", "playit.gg did not give the agent key. Try again.");
            _playitClaimLink = null;
            _playitClaimCode = null;
            _playitClaimStatus = null;
            await CompletePlayitLinkAsync(secret);
        }
        catch (OperationCanceledException)
        {
            _playitClaimLink = null;
            _playitClaimCode = null;
            _playitClaimStatus = null;
            _playitMessage = "Linking canceled.";
            _playitMessageColor = UiTheme.Muted;
        }
        catch (Exception exception)
        {
            _playitClaimLink = null;
            _playitClaimCode = null;
            _playitClaimStatus = null;
            _playitMessage = "Linking failed: " + exception.Message;
            _playitMessageColor = UiTheme.Danger;
        }
        finally
        {
            if (ReferenceEquals(_playitClaimCts, cts)) _playitClaimCts = null;
            cts.Dispose();
            _playitSignature = BuildPlayitSignature();
            ReloadPlayitPage();
        }
    }

    private void CancelPlayitClaim()
    {
        try
        {
            _playitClaimCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private async Task CompletePlayitLinkAsync(string secret)
    {
        _playitSecret = secret.Trim();
        _playitAgent.SaveSecret(_playitSecret);
        _playitLastFetch = DateTime.MinValue;
        _playitMessage = "Account linked. Starting your playit.gg agent…";
        _playitMessageColor = UiTheme.Success;
        await RefreshPlayitDataAsync(force: true, quiet: true);
        try
        {
            await StartPlayitAgentCoreAsync();
        }
        catch (Exception exception)
        {
            _playitMessage = "Account linked, but the agent could not start: " + exception.Message;
            _playitMessageColor = UiTheme.Danger;
        }
        _playitSignature = BuildPlayitSignature();
        ReloadPlayitPage();
    }

    private async Task SavePlayitKeyAsync(string rawKey)
    {
        if (_playitBusy) return;
        var key = (rawKey ?? string.Empty).Trim();
        if (key.Length < 32)
        {
            _playitMessage = "That key looks too short. Paste the full agent secret key.";
            _playitMessageColor = UiTheme.Danger;
            ReloadPlayitPage();
            return;
        }
        _playitBusy = true;
        _playitBusyText = "Checking the key with playit.gg…";
        ReloadPlayitPage();
        try
        {
            await _playitApi.GetAgentDataAsync(key, CancellationToken.None);
            _playitBusy = false;
            _playitBusyText = string.Empty;
            _playitMessage = null;
            await CompletePlayitLinkAsync(key);
        }
        catch (Exception exception)
        {
            _playitBusy = false;
            _playitBusyText = string.Empty;
            _playitMessage = "Key check failed: " + exception.Message;
            _playitMessageColor = UiTheme.Danger;
            ReloadPlayitPage();
        }
    }

    private async Task StartPlayitAgentAsync()
    {
        if (_playitBusy || _playitSecret is null) return;
        try
        {
            await StartPlayitAgentCoreAsync();
        }
        catch (Exception exception)
        {
            _playitMessage = "Agent could not start: " + exception.Message;
            _playitMessageColor = UiTheme.Danger;
        }
        _playitSignature = BuildPlayitSignature();
        ReloadPlayitPage();
    }

    private async Task StartPlayitAgentCoreAsync()
    {
        if (_playitSecret is null) return;
        _playitBusy = true;
        _playitBusyText = "Preparing playit agent…";
        ReloadPlayitPage();
        try
        {
            var progress = CreatePlayitProgress();
            await Task.Run(() => _playitAgent.EnsureBinaryAsync(progress, CancellationToken.None));
            if (!_playitAgent.IsRunning) _playitAgent.Start(_playitSecret);
            _playitMessage = "Playit.gg agent is running.";
            _playitMessageColor = UiTheme.Success;
        }
        finally
        {
            _playitBusy = false;
            _playitBusyText = string.Empty;
        }
    }

    private void StopPlayitAgent()
    {
        _playitAgent.Stop();
        _playitMessage = "Playit.gg agent stopped. Tunnels are offline.";
        _playitMessageColor = UiTheme.Muted;
        _playitSignature = BuildPlayitSignature();
        ReloadPlayitPage();
    }

    private async Task UnlinkPlayitAsync()
    {
        if (_playitBusy) return;
        var answer = MessageBox.Show(this, "Unlink this playit.gg account?\n\nMineDock stops the agent and deletes the saved key from this PC. Your tunnels stay on playit.gg.", "Unlink playit.gg", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        _playitClaimCts?.Cancel();
        _playitAgent.Stop();
        _playitAgent.ClearSecret();
        _playitSecret = null;
        _playitAgentId = null;
        _playitTunnels = Array.Empty<PlayitTunnel>();
        _playitLastFetch = DateTime.MinValue;
        _playitMessage = "Account unlinked.";
        _playitMessageColor = UiTheme.Muted;
        _playitSignature = BuildPlayitSignature();
        ReloadPlayitPage();
        await Task.CompletedTask;
    }

    private async Task CreatePlayitTunnelAsync(MinecraftServerProfile profile)
    {
        if (_playitSecret is null || _playitBusy) return;
        _playitBusy = true;
        _playitBusyText = "Preparing playit agent…";
        ReloadPlayitPage();
        try
        {
            var progress = CreatePlayitProgress();
            await Task.Run(() => _playitAgent.EnsureBinaryAsync(progress, CancellationToken.None));
            if (!_playitAgent.IsRunning) _playitAgent.Start(_playitSecret);
            _playitBusyText = "Creating tunnel on playit.gg…";
            UpdatePlayitHero();
            var data = await _playitApi.GetAgentDataAsync(_playitSecret, CancellationToken.None);
            _playitAgentId = data.AgentId;
            _playitTunnels = data.Tunnels;
            _playitLastFetch = DateTime.UtcNow;
            var existing = FindTunnelForPort(profile.Port);
            string? tunnelId = existing?.Id;
            if (existing is null)
            {
                tunnelId = await _playitApi.CreateTunnelAsync(_playitSecret, data.AgentId, BuildTunnelName(profile), profile.Port, CancellationToken.None);
                _playitMessage = "Tunnel created. Waiting for its public address…";
                _playitMessageColor = UiTheme.AccentBright;
            }
            _playitBusyText = "Waiting for the public address…";
            UpdatePlayitHero();
            for (var attempt = 0; attempt < 10; attempt++)
            {
                await Task.Delay(2000);
                await RefreshPlayitDataAsync(force: true, quiet: true);
                var tunnel = _playitTunnels.FirstOrDefault(t => t.Id == tunnelId);
                if (tunnel is not null && !string.IsNullOrWhiteSpace(tunnel.DisplayAddress)) break;
            }
            await RefreshPlayitDataAsync(force: true, quiet: true);
            var ready = _playitTunnels.FirstOrDefault(t => t.Id == tunnelId);
            if (ready is not null && !string.IsNullOrWhiteSpace(ready.DisplayAddress))
            {
                _playitMessage = "Tunnel is ready. Share the address with your friends.";
                _playitMessageColor = UiTheme.Success;
            }
            else
            {
                _playitMessage = "Tunnel created. The public address is not ready yet. Wait a moment.";
                _playitMessageColor = UiTheme.Warning;
            }
        }
        catch (Exception exception)
        {
            _playitMessage = "Could not create the tunnel: " + exception.Message;
            _playitMessageColor = UiTheme.Danger;
        }
        finally
        {
            _playitBusy = false;
            _playitBusyText = string.Empty;
            _playitSignature = BuildPlayitSignature();
            ReloadPlayitPage();
        }
    }

    private async Task RemovePlayitTunnelAsync(PlayitTunnel tunnel)
    {
        if (_playitSecret is null || _playitBusy) return;
        var answer = MessageBox.Show(this, $"Remove the tunnel \"{tunnel.Name}\"?\n\nThe public address stops working. You can create the tunnel again at any time.", "Remove tunnel", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        _playitBusy = true;
        _playitBusyText = "Removing tunnel…";
        ReloadPlayitPage();
        try
        {
            await _playitApi.DeleteTunnelAsync(_playitSecret, tunnel.Id, CancellationToken.None);
            _playitMessage = "Tunnel removed.";
            _playitMessageColor = UiTheme.Muted;
            await RefreshPlayitDataAsync(force: true, quiet: true);
        }
        catch (Exception exception)
        {
            _playitMessage = "Could not remove the tunnel: " + exception.Message;
            _playitMessageColor = UiTheme.Danger;
        }
        finally
        {
            _playitBusy = false;
            _playitBusyText = string.Empty;
            _playitSignature = BuildPlayitSignature();
            ReloadPlayitPage();
        }
    }

    private async Task RefreshPlayitDataAsync(bool force, bool quiet)
    {
        if (_playitSecret is null)
        {
            _playitAgentId = null;
            _playitTunnels = Array.Empty<PlayitTunnel>();
            return;
        }
        if (!force && DateTime.UtcNow - _playitLastFetch < TimeSpan.FromSeconds(15)) return;
        try
        {
            var data = await _playitApi.GetAgentDataAsync(_playitSecret, CancellationToken.None);
            _playitAgentId = data.AgentId;
            _playitTunnels = data.Tunnels;
            _playitLastFetch = DateTime.UtcNow;
        }
        catch (PlayitApiException exception)
        {
            if (quiet) return;
            _playitMessage = "playit.gg: " + exception.Message;
            _playitMessageColor = UiTheme.Danger;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            if (quiet) return;
            _playitMessage = "Could not reach playit.gg. Check your internet connection.";
            _playitMessageColor = UiTheme.Danger;
        }
    }

    private async Task RefreshPlayitOnOpenAsync()
    {
        if (_playitSecret is null) return;
        await RefreshPlayitDataAsync(force: true, quiet: false);
        if (IsDisposed) return;
        _playitSignature = BuildPlayitSignature();
        if (_currentPage == "Playit.gg") ReloadPlayitPage();
    }

    private async Task InitializePlayitAsync()
    {
        try
        {
            if (_playitSecret is null) return;
            if (_playitAgent.IsBinaryInstalled && !_playitAgent.IsRunning)
            {
                try
                {
                    _playitAgent.Start(_playitSecret);
                }
                catch (Exception exception)
                {
                    _playitMessage = "Agent could not start: " + exception.Message;
                    _playitMessageColor = UiTheme.Danger;
                }
            }
            await RefreshPlayitDataAsync(force: true, quiet: true);
            _playitSignature = BuildPlayitSignature();
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                BeginInvoke((Action)(() =>
                {
                    if (!IsDisposed && (_currentPage == "Dashboard" || _currentPage == "Playit.gg")) ShowPage(_currentPage);
                }));
                return;
            }
            if (_currentPage == "Dashboard" || _currentPage == "Playit.gg") ShowPage(_currentPage);
        }
        catch (Exception)
        {
        }
    }

    private async Task PollPlayitAsync()
    {
        if (_playitSecret is null || _playitBusy || !IsHandleCreated || IsDisposed) return;
        if (_currentPage != "Playit.gg") return;
        if (_playitKeyBox is { IsDisposed: false, Focused: true }) return;
        try
        {
            var data = await _playitApi.GetAgentDataAsync(_playitSecret, CancellationToken.None);
            if (IsDisposed) return;
            _playitAgentId = data.AgentId;
            _playitTunnels = data.Tunnels;
            _playitLastFetch = DateTime.UtcNow;
            var signature = BuildPlayitSignature();
            if (signature != _playitSignature)
            {
                _playitSignature = signature;
                if (!IsDisposed && _currentPage == "Playit.gg") ReloadPlayitPage();
            }
        }
        catch (Exception)
        {
        }
    }

    private void HandlePlayitAgentStateChanged()
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke((Action)(() =>
            {
                if (IsDisposed || _playitBusy) return;
                if (_currentPage == "Playit.gg") ReloadPlayitPage();
            }));
        }
        catch (InvalidOperationException)
        {
        }
    }

    private string BuildPlayitSignature()
    {
        var tunnels = string.Join("|", _playitTunnels.OrderBy(t => t.Id, StringComparer.Ordinal).Select(t => $"{t.Id}:{t.DisplayAddress}:{t.LocalPort}:{t.DisabledReason}:{t.Name}"));
        return $"{_playitAgent.IsRunning}|{tunnels}";
    }

    private PlayitTunnel? FindTunnelForPort(int port) => _playitTunnels.FirstOrDefault(t => t.LocalPort == port);

    private static string? AddressFor(PlayitTunnel tunnel) => string.IsNullOrWhiteSpace(tunnel.DisplayAddress) ? null : tunnel.DisplayAddress.Trim();

    private static string BuildTunnelName(MinecraftServerProfile profile)
    {
        var builder = new StringBuilder();
        foreach (var character in profile.Name) builder.Append(character >= 32 && character < 127 ? character : '-');
        var name = builder.ToString().Trim().Trim('-');
        if (name.Length > 60) name = name[..60].Trim();
        if (name.Length < 3) name = "MineDock-" + profile.Port;
        return name;
    }

    private void UpdatePlayitHero()
    {
        if (_playitHero is { IsDisposed: false }) _playitHero.Invalidate();
    }

    private IProgress<string> CreatePlayitProgress() => new Progress<string>(text =>
    {
        _playitBusyText = text;
        UpdatePlayitHero();
    });

    private void CopyToClipboard(string? text, string message)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            Clipboard.SetText(text);
            _playitMessage = message;
            _playitMessageColor = UiTheme.AccentBright;
        }
        catch (Exception)
        {
            _playitMessage = "Could not copy to the clipboard.";
            _playitMessageColor = UiTheme.Danger;
        }
        ReloadPlayitPage();
    }

    private static void OpenExternalUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception)
        {
        }
    }

    private sealed class AddServerDialog : Form
    {
        private const int HeaderHeight = 96;
        private readonly string _serversDirectory;
        private readonly TextBox _name = new() { Text = "My Minecraft Server" };
        private readonly PickerButton _software = new();
        private readonly PickerButton _version = new();
        private readonly TextBox _jarPath = new() { ReadOnly = true };
        private readonly TextBox _memory = new() { Text = Math.Min(4096, MachineLimits.MaxServerMemoryMb).ToString(), MaxLength = 6 };
        private readonly TextBox _port = new() { Text = "25565", MaxLength = 6 };
        private readonly ToggleSwitch _eula = new();
        private readonly ModernProgressBar _progress = new() { Visible = false };
        private readonly Label _status = new();
        private readonly ModernButton _addButton = new() { Text = "Add server", IconKind = UiIcon.Plus, Style = ButtonStyle.Primary, Size = new Size(128, 42), ContainerColor = UiTheme.Surface };
        private readonly ModernButton _cancelButton = new() { Text = "Cancel", Style = ButtonStyle.Secondary, Size = new Size(96, 42), ContainerColor = UiTheme.Surface };
        private readonly IconButton _closeButton = new() { IconKind = UiIcon.Close, ContainerColor = Color.FromArgb(35, 38, 60), Size = new Size(32, 32) };
        private readonly Button _browseButton = new ModernButton { Text = "Browse", IconKind = UiIcon.FolderOpen, Style = ButtonStyle.Secondary, Size = new Size(110, 40), ContainerColor = UiTheme.Surface };
        private readonly CancellationTokenSource _lifetimeCts = new();
        private CancellationTokenSource? _versionLoadCts;
        private CancellationTokenSource? _addCts;
        private int _selectedSoftwareIndex = 2;
        private string? _selectedVersion;
        private IReadOnlyList<string> _versions = Array.Empty<string>();
        private string _lastSuggestedName = "My Minecraft Server";
        private bool _loadingVersions;
        private MinecraftServerProfile? _preparedProfile;

        public MinecraftServerProfile PreparedProfile => _preparedProfile
            ?? throw new InvalidOperationException("The server profile has not been prepared.");

        public AddServerDialog(string serversDirectory)
        {
            _serversDirectory = serversDirectory;
            Text = "Add Minecraft server";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(620, 596);
            BackColor = UiTheme.Surface;
            ForeColor = UiTheme.Text;
            Font = UiTheme.Regular95;
            ShowInTaskbar = false;
            KeyPreview = true;
            BuildUi();
            Shown += async (_, _) => await LoadVersionsAsync();
            FormClosed += (_, _) =>
            {
                _lifetimeCts.Cancel();
                _versionLoadCts?.Cancel();
                _addCts?.Cancel();
                _versionLoadCts?.Dispose();
                _addCts?.Dispose();
                _lifetimeCts.Dispose();
            };
            KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape) CancelOrClose(null, EventArgs.Empty);
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int csDropShadow = 0x20000;
                var parameters = base.CreateParams;
                parameters.ClassStyle |= csDropShadow;
                return parameters;
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr windowHandle, int attribute, ref int value, int valueSize);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr windowHandle, int message, IntPtr wParam, IntPtr lParam);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var dark = 1;
            if (DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
            }
            var corners = 2;
            DwmSetWindowAttribute(Handle, 33, ref corners, sizeof(int));
        }

        private void BuildUi()
        {
            var headerColor = Color.FromArgb(35, 38, 60);
            Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var headerBrush = new SolidBrush(headerColor)) g.FillRectangle(headerBrush, 0, 0, ClientSize.Width, HeaderHeight);
                using (var glow = new SolidBrush(UiTheme.WithAlpha(UiTheme.Accent, 34))) g.FillEllipse(glow, -70, -90, 250, 250);
                using (var ring = new Pen(UiTheme.WithAlpha(UiTheme.AccentBright, 30), 1.2f)) g.DrawEllipse(ring, -110, -130, 330, 330);
                using (var line = new Pen(UiTheme.Border)) g.DrawLine(line, 0, HeaderHeight, ClientSize.Width, HeaderHeight);
                TextRenderer.DrawText(g, "Add a Minecraft server", UiTheme.Bold16, new Rectangle(28, 22, ClientSize.Width - 110, 30), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, "Pick software and a version, or use a local JAR file.", UiTheme.Regular9, new Rectangle(29, 55, ClientSize.Width - 110, 22), Color.FromArgb(196, 202, 228), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                using var footer = new Pen(UiTheme.BorderSoft);
                g.DrawLine(footer, 28, 516, ClientSize.Width - 28, 516);
            };
            MouseDown += (_, e) =>
            {
                if (e.Button != MouseButtons.Left || e.Y > HeaderHeight) return;
                ReleaseCapture();
                SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            };

            _closeButton.Location = new Point(ClientSize.Width - 46, 15);
            _closeButton.Click += (_, _) => CancelOrClose(null, EventArgs.Empty);
            Controls.Add(_closeButton);

            AddCaption("SERVER NAME", 28, 112);
            _name.Font = UiTheme.Regular95;
            Controls.Add(MakeField(_name, 28, 134, 564));

            AddCaption("SOFTWARE", 28, 188);
            AddCaption("VERSION", 313, 188);
            _software.Font = UiTheme.Regular95;
            _software.ContainerColor = UiTheme.Surface;
            _software.FillColor = UiTheme.Input;
            _software.SetBounds(28, 210, 275, 40);
            _software.Text = McJarFilesApiClient.SupportedSoftware[_selectedSoftwareIndex].DisplayName;
            _software.Click += (_, _) =>
            {
                if (_loadingVersions && _versions.Count == 0) return;
                var names = McJarFilesApiClient.SupportedSoftware.Select(item => item.DisplayName).ToList();
                _software.ShowMenu(names, _selectedSoftwareIndex, index =>
                {
                    if (index == _selectedSoftwareIndex) return;
                    _selectedSoftwareIndex = index;
                    _software.Text = names[index];
                    _ = LoadVersionsAsync();
                });
            };
            _version.Font = UiTheme.Regular95;
            _version.ContainerColor = UiTheme.Surface;
            _version.FillColor = UiTheme.Input;
            _version.Placeholder = "Choose a version";
            _version.SetBounds(313, 210, 279, 40);
            _version.Enabled = false;
            _version.Click += (_, _) =>
            {
                if (_loadingVersions || _versions.Count == 0) return;
                var current = _selectedVersion is null ? -1 : IndexOf(_versions, _selectedVersion);
                _version.ShowMenu(_versions, current, index =>
                {
                    if (index < 0 || index >= _versions.Count) return;
                    _selectedVersion = _versions[index];
                    _version.Text = _selectedVersion;
                    SuggestServerName();
                });
            };
            Controls.Add(_software);
            Controls.Add(_version);

            AddCaption("OR USE A LOCAL SERVER JAR", 28, 264);
            _jarPath.Font = UiTheme.Regular95;
            _jarPath.PlaceholderText = "No local file selected";
            Controls.Add(MakeField(_jarPath, 28, 286, 444));
            _browseButton.Click += (_, _) => BrowseJar();
            _browseButton.SetBounds(482, 286, 110, 40);
            Controls.Add(_browseButton);

            _progress.SetBounds(28, 342, 564, 8);
            _progress.BackColor = UiTheme.Surface;
            Controls.Add(_progress);
            _status.AutoSize = false;
            _status.Bounds = new Rectangle(28, 354, 564, 20);
            _status.ForeColor = UiTheme.Muted;
            _status.BackColor = UiTheme.Surface;
            _status.Font = UiTheme.Small85;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.AutoEllipsis = true;
            Controls.Add(_status);

            AddCaption($"RAM (MB)  ·  MAX {MachineLimits.MaxServerMemoryMb:N0}", 28, 386);
            AddCaption("PORT", 313, 386);
            _memory.Font = UiTheme.Regular95;
            _port.Font = UiTheme.Regular95;
            AttachNumericFilter(_memory);
            AttachNumericFilter(_port);
            Controls.Add(MakeField(_memory, 28, 408, 275));
            Controls.Add(MakeField(_port, 313, 408, 279));

            _eula.BackColor = UiTheme.Surface;
            _eula.AccessibleName = "Accept Minecraft EULA";
            _eula.SetBounds(28, 466, 46, 26);
            Controls.Add(_eula);
            var eulaText = new Label
            {
                Text = "I accept the Minecraft EULA",
                AutoSize = true,
                ForeColor = UiTheme.TextSoft,
                BackColor = UiTheme.Surface,
                Font = UiTheme.Regular95,
                Location = new Point(86, 469)
            };
            Controls.Add(eulaText);
            var eulaLink = new LinkLabel
            {
                Text = "Read EULA",
                AutoSize = true,
                LinkColor = UiTheme.AccentBright,
                ActiveLinkColor = UiTheme.Text,
                BackColor = UiTheme.Surface,
                Font = UiTheme.Regular95,
                Location = new Point(292, 469)
            };
            eulaLink.LinkClicked += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo("https://www.minecraft.net/eula") { UseShellExecute = true }); }
                catch { }
            };
            Controls.Add(eulaLink);

            _cancelButton.Location = new Point(ClientSize.Width - 28 - 128 - 10 - 96, 530);
            _cancelButton.Click += CancelOrClose;
            _addButton.Location = new Point(ClientSize.Width - 28 - 128, 530);
            _addButton.Click += async (_, _) => await PrepareAndAcceptAsync();
            Controls.Add(_cancelButton);
            Controls.Add(_addButton);
        }

        private void AddCaption(string text, int x, int y)
        {
            Controls.Add(new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = UiTheme.Muted,
                BackColor = UiTheme.Surface,
                Font = UiTheme.Bold85,
                Location = new Point(x, y)
            });
        }

        private FieldHost MakeField(TextBox box, int x, int y, int width)
        {
            box.BorderStyle = BorderStyle.None;
            box.BackColor = UiTheme.Input;
            box.ForeColor = UiTheme.Text;
            var host = new FieldHost(box, UiTheme.Surface) { FillColor = UiTheme.Input };
            host.SetBounds(x, y, width, 40);
            return host;
        }

        private static int IndexOf(IReadOnlyList<string> items, string value)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i], value, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        public async Task<MinecraftServerProfile> PrepareProfileAsync(string serversDirectory)
        {
            var id = Guid.NewGuid().ToString("N");
            var selectedSoftware = _selectedSoftwareIndex >= 0 && _selectedSoftwareIndex < McJarFilesApiClient.SupportedSoftware.Count
                ? McJarFilesApiClient.SupportedSoftware[_selectedSoftwareIndex]
                : null;
            var selectedVersion = _selectedVersion;
            var isApiDownload = string.IsNullOrWhiteSpace(_jarPath.Text);
            if (isApiDownload && (selectedSoftware is null || string.IsNullOrWhiteSpace(selectedVersion)))
            {
                throw new InvalidOperationException("Select a server software and version before adding the server.");
            }
            if (!TryParseRange(_memory.Text, 512, MachineLimits.MaxServerMemoryMb, out var memory))
            {
                throw new InvalidOperationException($"RAM must be a number between 512 and {MachineLimits.MaxServerMemoryMb:N0} MB.");
            }
            if (!TryParseRange(_port.Text, 1, 65535, out var port))
            {
                throw new InvalidOperationException("Port must be a number between 1 and 65535.");
            }

            var profile = new MinecraftServerProfile
            {
                Id = id,
                Name = string.IsNullOrWhiteSpace(_name.Text) ? "My Minecraft Server" : _name.Text.Trim(),
                DirectoryPath = Path.Combine(serversDirectory, id),
                JarFileName = "server.jar",
                SoftwareName = isApiDownload ? selectedSoftware!.DisplayName : "Local JAR",
                SoftwareVersion = isApiDownload ? selectedVersion! : string.Empty,
                MemoryMb = memory,
                Port = port,
                EulaAccepted = _eula.Checked
            };
            Directory.CreateDirectory(profile.DirectoryPath);
            try
            {
                var token = _addCts?.Token ?? _lifetimeCts.Token;
                if (isApiDownload)
                {
                    var progress = new Progress<double>(value =>
                    {
                        if (IsDisposed) return;
                        _progress.Value = (float)value;
                        _status.Text = value >= 1 ? "Download complete." : $"Downloading server JAR... {value:P0}";
                    });
                    var client = new McJarFilesApiClient();
                    await Task.Run(() => client.DownloadJarAsync(selectedSoftware!, selectedVersion!, profile.JarPath, progress, token), token);
                }
                else
                {
                    var progress = new Progress<double>(value =>
                    {
                        if (IsDisposed) return;
                        _progress.Value = (float)value;
                        _status.Text = $"Copying local server JAR... {value:P0}";
                    });
                    await CopyFileAsync(_jarPath.Text, profile.JarPath, progress, token);
                }
                return profile;
            }
            catch
            {
                if (Directory.Exists(profile.DirectoryPath))
                {
                    try { Directory.Delete(profile.DirectoryPath, recursive: true); }
                    catch { }
                }
                throw;
            }
        }

        private async Task LoadVersionsAsync()
        {
            if (IsDisposed || _selectedSoftwareIndex < 0 || _selectedSoftwareIndex >= McJarFilesApiClient.SupportedSoftware.Count) return;
            var software = McJarFilesApiClient.SupportedSoftware[_selectedSoftwareIndex];
            _versionLoadCts?.Cancel();
            _versionLoadCts?.Dispose();
            _versionLoadCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
            var token = _versionLoadCts.Token;
            _loadingVersions = true;
            _versions = Array.Empty<string>();
            _selectedVersion = null;
            _version.Enabled = false;
            _version.Text = "Loading…";
            _status.Text = "Loading available versions from MCJarFiles…";
            try
            {
                var client = new McJarFilesApiClient();
                var versions = await Task.Run(() => client.GetVersionsAsync(software, token), token);
                if (token.IsCancellationRequested || IsDisposed) return;
                _versions = versions;
                _version.Enabled = true;
                if (versions.Count > 0)
                {
                    _selectedVersion = versions[0];
                    _version.Text = versions[0];
                }
                else
                {
                    _version.Text = string.Empty;
                }
                _status.Text = $"{versions.Count} versions available.";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                if (!IsDisposed)
                {
                    _status.Text = "Could not load versions.";
                    _version.Text = "Unavailable";
                    MessageBox.Show(this, $"Could not load MCJarFiles versions:\n{exception.Message}", "Version list failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                _loadingVersions = false;
                if (!IsDisposed) SuggestServerName();
            }
        }

        private async Task PrepareAndAcceptAsync()
        {
            if (IsDisposed) return;
            if (string.IsNullOrWhiteSpace(_name.Text))
            {
                MessageBox.Show(this, "Enter a name for the server.", "Server name required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(_jarPath.Text) && (_selectedSoftwareIndex < 0 || string.IsNullOrWhiteSpace(_selectedVersion)))
            {
                MessageBox.Show(this, "Select an available MCJarFiles version or choose a local .jar file.", "Server version required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!string.IsNullOrWhiteSpace(_jarPath.Text) && (!File.Exists(_jarPath.Text) || !string.Equals(Path.GetExtension(_jarPath.Text), ".jar", StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(this, "Select a valid Minecraft server .jar file.", "Server JAR required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!TryParseRange(_memory.Text, 512, MachineLimits.MaxServerMemoryMb, out _))
            {
                MessageBox.Show(this, $"RAM must be a number between 512 and {MachineLimits.MaxServerMemoryMb:N0} MB ({MachineLimits.MemoryCapPercent}% of this PC's RAM).", "Invalid memory", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!TryParseRange(_port.Text, 1, 65535, out _))
            {
                MessageBox.Show(this, "Port must be a number between 1 and 65535.", "Invalid port", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _addButton.Enabled = false;
            _browseButton.Enabled = false;
            _software.Enabled = false;
            _version.Enabled = false;
            _name.Enabled = false;
            _memory.Enabled = false;
            _port.Enabled = false;
            _eula.Enabled = false;
            _progress.Visible = true;
            _progress.Value = 0;
            _addCts?.Dispose();
            _addCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
            try
            {
                _status.Text = string.IsNullOrWhiteSpace(_jarPath.Text) ? "Connecting to MCJarFiles..." : "Preparing local JAR...";
                var profile = await PrepareProfileAsync(_serversDirectory);
                _preparedProfile = profile;
                if (!IsDisposed) DialogResult = DialogResult.OK;
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed)
                {
                    _status.Text = "Operation canceled.";
                    RestoreControls();
                }
            }
            catch (Exception exception)
            {
                if (!IsDisposed)
                {
                    _status.Text = "Could not add server.";
                    MessageBox.Show(this, $"Could not add the server:\n{exception.Message}", "Add server failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RestoreControls();
                }
            }
        }

        private void RestoreControls()
        {
            _addCts?.Dispose();
            _addCts = null;
            _progress.Visible = false;
            _addButton.Enabled = true;
            _browseButton.Enabled = true;
            _software.Enabled = true;
            _version.Enabled = !_loadingVersions && _versions.Count > 0;
            _name.Enabled = true;
            _memory.Enabled = true;
            _port.Enabled = true;
            _eula.Enabled = true;
            _cancelButton.Enabled = true;
        }

        private void CancelOrClose(object? sender, EventArgs e)
        {
            if (_addCts is not null && !_addCts.IsCancellationRequested)
            {
                _status.Text = "Canceling...";
                _cancelButton.Enabled = false;
                _addCts.Cancel();
                return;
            }
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private void BrowseJar()
        {
            using var dialog = new OpenFileDialog { Filter = "Minecraft server JAR (*.jar)|*.jar|All files (*.*)|*.*", CheckFileExists = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            _jarPath.Text = dialog.FileName;
            _progress.Visible = false;
            _status.Text = "Using a local server JAR.";
            if (_name.Text == _lastSuggestedName || _name.Text == "My Minecraft Server")
            {
                _name.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
                _lastSuggestedName = _name.Text;
            }
        }

        private void SuggestServerName()
        {
            if (_loadingVersions || _selectedVersion is null) return;
            var softwareName = _selectedSoftwareIndex >= 0 && _selectedSoftwareIndex < McJarFilesApiClient.SupportedSoftware.Count
                ? McJarFilesApiClient.SupportedSoftware[_selectedSoftwareIndex].DisplayName
                : "Server";
            if (_name.Text == _lastSuggestedName || _name.Text == "My Minecraft Server")
            {
                _lastSuggestedName = $"{softwareName} {_selectedVersion}";
                _name.Text = _lastSuggestedName;
            }
        }

        private static async Task CopyFileAsync(string sourcePath, string destinationPath, IProgress<double> progress, CancellationToken cancellationToken)
        {
            await using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            await using var destination = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            var buffer = new byte[81920];
            long bytesCopied = 0;
            int bytesRead;
            while ((bytesRead = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
                bytesCopied += bytesRead;
                progress.Report(Math.Clamp((double)bytesCopied / source.Length, 0, 1));
            }
        }
    }
}
