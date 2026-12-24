using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NAudio.Vorbis;
using NAudio.Wave;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MineDockApplicationContext());
    }
}

internal sealed class MineDockApplicationContext : ApplicationContext
{
    private readonly LoadingForm _loadingForm = new();

    public MineDockApplicationContext()
    {
        MainForm = _loadingForm;
        _loadingForm.LoadingCompleted += ShowMainForm;
        _loadingForm.Show();
    }

    private void ShowMainForm(object? sender, EventArgs e)
    {
        var mainForm = new MainForm(_loadingForm.LoadedAssets);
        MainForm = mainForm;
        mainForm.Show();
        _loadingForm.Close();
    }
}

internal sealed class MainForm : Form
{
    private readonly IReadOnlyDictionary<string, byte[]> _loadedAssets;
    private TitleBarPanel? _titleBar;
    private readonly Panel _appContent = new();
    private ServerDashboardControl? _dashboardControl;
    private bool _allowClose;
    private MemoryStream? _iconStream;
    private MemoryStream? _loadingSoundStream;
    private VorbisWaveReader? _loadingSoundReader;
    private WaveOut? _loadingSoundOutput;
    private Icon? _windowIcon;
    private Image? _titleBarIcon;

    protected override CreateParams CreateParams
    {
        get
        {
            const int wsThickFrame = 0x00040000;
            const int wsMinimizeBox = 0x00020000;
            const int wsMaximizeBox = 0x00010000;
            const int wsSysMenu = 0x00080000;

            var parameters = base.CreateParams;
            parameters.Style |= wsThickFrame | wsMinimizeBox | wsMaximizeBox | wsSysMenu;
            return parameters;
        }
    }

    public MainForm(IReadOnlyDictionary<string, byte[]> loadedAssets)
    {
        _loadedAssets = loadedAssets;
        Text = "MineDock";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        MinimumSize = new Size(1280, 720);
        ClientSize = new Size(1280, 720);
        BackColor = UiTheme.Background;
        ForeColor = UiTheme.Text;
        Font = UiTheme.Regular9;

        var iconPath = Path.Combine("Img", "icon.ico");
        if (!_loadedAssets.TryGetValue(iconPath, out var iconData))
        {
            throw new InvalidOperationException($"The application icon '{iconPath}' was not loaded.");
        }

        _iconStream = new MemoryStream(iconData);
        _windowIcon = new Icon(_iconStream);
        Icon = _windowIcon;
        _titleBarIcon = _windowIcon.ToBitmap();

        BuildShell();
        _dashboardControl = new ServerDashboardControl(_loadedAssets) { Dock = DockStyle.Fill };
        _appContent.Controls.Add(_dashboardControl);
        FormClosing += HandleFormClosing;
    }

    private void BuildShell()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = BackColor,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var titleBar = new TitleBarPanel { Dock = DockStyle.Fill, IconImage = _titleBarIcon, Margin = Padding.Empty };
        _titleBar = titleBar;
        titleBar.MinimizeRequested += () => WindowState = FormWindowState.Minimized;
        titleBar.MaximizeRequested += ToggleWindowState;
        titleBar.CloseRequested += Close;
        titleBar.ToggleRequested += ToggleWindowState;
        titleBar.DragRequested += () =>
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        };

        _appContent.Dock = DockStyle.Fill;
        _appContent.BackColor = BackColor;
        _appContent.Margin = Padding.Empty;

        root.Controls.Add(titleBar, 0, 0);
        root.Controls.Add(_appContent, 0, 1);
        Controls.Add(root);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_titleBar is not null) _titleBar.Maximized = WindowState == FormWindowState.Maximized;
    }

    private async void HandleFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose || _dashboardControl is null || !_dashboardControl.IsServerRunning)
        {
            return;
        }

        e.Cancel = true;
        var result = MessageBox.Show(this, "A local Minecraft server is still running. Stop it and close MineDock?", "Server is running", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (result != DialogResult.Yes)
        {
            return;
        }

        Enabled = false;
        try
        {
            await _dashboardControl.StopRunningServerAsync();
            _allowClose = true;
            Close();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"The server could not be stopped:\n{exception.Message}", "Shutdown failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!_allowClose && !IsDisposed) Enabled = true;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        var darkMode = 1;
        var result = DwmSetWindowAttribute(Handle, 20, ref darkMode, sizeof(int));
        if (result != 0)
        {
            DwmSetWindowAttribute(Handle, 19, ref darkMode, sizeof(int));
        }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr windowHandle, int attribute, ref int value, int valueSize);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr windowHandle, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr windowHandle, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitorHandle, ref MonitorInfo monitorInfo);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr windowHandle);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect WorkArea;
        public uint Flags;
    }

    protected override void WndProc(ref Message message)
    {
        const int wmNcHitTest = 0x84;
        const int htLeft = 10;
        const int htRight = 11;
        const int htTop = 12;
        const int htTopLeft = 13;
        const int htTopRight = 14;
        const int htBottom = 15;
        const int htBottomLeft = 16;
        const int htBottomRight = 17;
        const int resizeBorder = 8;
        const int wmGetMinMaxInfo = 0x24;

        base.WndProc(ref message);
        if (message.Msg == wmGetMinMaxInfo)
        {
            SetMaximizedBounds(message.LParam);
            return;
        }

        if (message.Msg != wmNcHitTest || WindowState == FormWindowState.Maximized)
        {
            return;
        }

        var point = PointToClient(Cursor.Position);
        var left = point.X <= resizeBorder;
        var right = point.X >= ClientSize.Width - resizeBorder;
        var top = point.Y <= resizeBorder;
        var bottom = point.Y >= ClientSize.Height - resizeBorder;

        if (top && left) message.Result = (IntPtr)htTopLeft;
        else if (top && right) message.Result = (IntPtr)htTopRight;
        else if (bottom && left) message.Result = (IntPtr)htBottomLeft;
        else if (bottom && right) message.Result = (IntPtr)htBottomRight;
        else if (left) message.Result = (IntPtr)htLeft;
        else if (right) message.Result = (IntPtr)htRight;
        else if (top) message.Result = (IntPtr)htTop;
        else if (bottom) message.Result = (IntPtr)htBottom;
    }

    private void SetMaximizedBounds(IntPtr infoPointer)
    {
        const uint monitorDefaultToNearest = 2;
        const int smCxSizeFrame = 32;
        const int smCySizeFrame = 33;
        const int smCxPaddedBorder = 92;
        var monitorHandle = MonitorFromWindow(Handle, monitorDefaultToNearest);
        var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitorHandle == IntPtr.Zero || !GetMonitorInfo(monitorHandle, ref monitorInfo))
        {
            return;
        }

        var dpi = GetDpiForWindow(Handle);
        var frameX = dpi == 0 ? 0 : GetSystemMetricsForDpi(smCxSizeFrame, dpi) + GetSystemMetricsForDpi(smCxPaddedBorder, dpi);
        var frameY = dpi == 0 ? 0 : GetSystemMetricsForDpi(smCySizeFrame, dpi) + GetSystemMetricsForDpi(smCxPaddedBorder, dpi);

        var info = Marshal.PtrToStructure<MinMaxInfo>(infoPointer);
        info.MaxPosition = new NativePoint
        {
            X = monitorInfo.WorkArea.Left - monitorInfo.Monitor.Left - frameX,
            Y = monitorInfo.WorkArea.Top - monitorInfo.Monitor.Top - frameY
        };
        info.MaxSize = new NativePoint
        {
            X = monitorInfo.WorkArea.Right - monitorInfo.WorkArea.Left + frameX * 2,
            Y = monitorInfo.WorkArea.Bottom - monitorInfo.WorkArea.Top + frameY * 2
        };
        Marshal.StructureToPtr(info, infoPointer, false);
    }

    private void ToggleWindowState()
    {
        if (WindowState == FormWindowState.Maximized)
        {
            WindowState = FormWindowState.Normal;
        }
        else
        {
            WindowState = FormWindowState.Maximized;
            BringToFront();
            Activate();
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            var soundPath = Path.Combine("Sounds", "loading.ogg");
            if (!_loadedAssets.TryGetValue(soundPath, out var soundData)) return;
            _loadingSoundStream = new MemoryStream(soundData);
            _loadingSoundReader = new VorbisWaveReader(_loadingSoundStream);
            _loadingSoundOutput = new WaveOut { Volume = 0.5f };
            _loadingSoundOutput.Init(_loadingSoundReader);
            _loadingSoundOutput.Play();
        }
        catch (Exception)
        {
            _loadingSoundOutput?.Dispose();
            _loadingSoundOutput = null;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { _loadingSoundOutput?.Stop(); } catch (Exception) { }
            _loadingSoundOutput?.Dispose();
            _loadingSoundReader?.Dispose();
            _loadingSoundStream?.Dispose();
            _titleBarIcon?.Dispose();
            _windowIcon?.Dispose();
            _iconStream?.Dispose();
        }

        base.Dispose(disposing);
    }
}

internal enum TitleBarGlyph
{
    Minimize,
    Maximize,
    Restore,
    Close
}

internal sealed class TitleBarPanel : Panel
{
    private readonly TitleBarButton _minimizeButton = new() { Glyph = TitleBarGlyph.Minimize };
    private readonly TitleBarButton _maximizeButton = new() { Glyph = TitleBarGlyph.Maximize };
    private readonly TitleBarButton _closeButton = new() { Glyph = TitleBarGlyph.Close };
    private Image? _iconImage;
    private bool _maximized;

    public event Action? MinimizeRequested;
    public event Action? MaximizeRequested;
    public event Action? CloseRequested;
    public event Action? ToggleRequested;
    public event Action? DragRequested;

    public Image? IconImage
    {
        get => _iconImage;
        set
        {
            _iconImage = value;
            Invalidate();
        }
    }

    public bool Maximized
    {
        get => _maximized;
        set
        {
            if (_maximized == value) return;
            _maximized = value;
            _maximizeButton.Glyph = value ? TitleBarGlyph.Restore : TitleBarGlyph.Maximize;
        }
    }

    public TitleBarPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = UiTheme.TitleBar;
        Height = 40;
        _minimizeButton.ContainerColor = UiTheme.TitleBar;
        _maximizeButton.ContainerColor = UiTheme.TitleBar;
        _closeButton.ContainerColor = UiTheme.TitleBar;
        _minimizeButton.Click += (_, _) => MinimizeRequested?.Invoke();
        _maximizeButton.Click += (_, _) => MaximizeRequested?.Invoke();
        _closeButton.Click += (_, _) => CloseRequested?.Invoke();
        Controls.AddRange(new Control[] { _minimizeButton, _maximizeButton, _closeButton });
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        var y = (Height - 28) / 2;
        _closeButton.Location = new Point(Width - 12 - 40, y);
        _maximizeButton.Location = new Point(_closeButton.Left - 2 - 40, y);
        _minimizeButton.Location = new Point(_maximizeButton.Left - 2 - 40, y);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) DragRequested?.Invoke();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left) ToggleRequested?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        if (_iconImage is not null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_iconImage, new Rectangle(14, (Height - 18) / 2, 18, 18));
        }
        TextRenderer.DrawText(g, "MineDock", UiTheme.Bold95, new Rectangle(40, 0, 200, Height), Color.FromArgb(226, 229, 238), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        using var line = new Pen(Color.FromArgb(38, 41, 52));
        g.DrawLine(line, 0, Height - 1, Width, Height - 1);
    }
}

internal sealed class TitleBarButton : Button
{
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    private bool _hover;
    private float _hoverAmount;
    private TitleBarGlyph _glyph;

    public TitleBarGlyph Glyph
    {
        get => _glyph;
        set
        {
            if (_glyph == value) return;
            _glyph = value;
            Invalidate();
        }
    }

    public Color ContainerColor { get; set; } = UiTheme.TitleBar;

    public TitleBarButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Size = new Size(40, 28);
        Cursor = Cursors.Hand;
        TabStop = false;
        _anim.Tick += (_, _) =>
        {
            var target = _hover ? 1f : 0f;
            _hoverAmount += (target - _hoverAmount) * 0.35f;
            if (Math.Abs(target - _hoverAmount) < 0.01f)
            {
                _hoverAmount = target;
                _anim.Stop();
            }
            Invalidate();
        };
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        _anim.Start();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        _anim.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ContainerColor);
        var hoverColor = _glyph == TitleBarGlyph.Close ? Color.FromArgb(226, 72, 72) : Color.FromArgb(48, 52, 66);
        using (var path = UiTheme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 6))
        using (var brush = new SolidBrush(UiTheme.Blend(ContainerColor, hoverColor, _hoverAmount)))
            g.FillPath(brush, path);

        var color = UiTheme.Blend(Color.FromArgb(190, 196, 212), Color.White, _hoverAmount);
        var cx = Width / 2f;
        var cy = Height / 2f;
        using var pen = new Pen(color, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (_glyph)
        {
            case TitleBarGlyph.Minimize:
                g.DrawLine(pen, cx - 5f, cy, cx + 5f, cy);
                break;
            case TitleBarGlyph.Maximize:
                g.DrawRectangle(pen, cx - 5f, cy - 5f, 10f, 10f);
                break;
            case TitleBarGlyph.Restore:
                g.DrawRectangle(pen, cx - 5f, cy - 3f, 8f, 8f);
                g.DrawLines(pen, new[] { new PointF(cx - 3f, cy - 5f), new PointF(cx + 5f, cy - 5f), new PointF(cx + 5f, cy + 3f) });
                break;
            case TitleBarGlyph.Close:
                g.DrawLine(pen, cx - 5f, cy - 5f, cx + 5f, cy + 5f);
                g.DrawLine(pen, cx + 5f, cy - 5f, cx - 5f, cy + 5f);
                break;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class LoadingForm : Form
{
    private const int MinDisplayMilliseconds = 2400;
    private const int CornerRadius = 26;
    private readonly string _assetsDirectory = Path.Combine(AppContext.BaseDirectory, "Assets");
    private readonly Dictionary<string, byte[]> _loadedAssets = new(StringComparer.OrdinalIgnoreCase);
    private readonly PictureBox _animation = new();
    private MemoryStream? _animationStream;
    private MemoryStream? _iconStream;
    private Icon? _windowIcon;

    public IReadOnlyDictionary<string, byte[]> LoadedAssets => _loadedAssets;
    public event EventHandler? LoadingCompleted;

    public LoadingForm()
    {
        Text = "MineDock";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = true;
        ClientSize = new Size(480, 480);
        BackColor = UiTheme.TitleBar;

        _animation.Dock = DockStyle.Fill;
        _animation.SizeMode = PictureBoxSizeMode.Zoom;
        _animation.BackColor = BackColor;
        _animation.TabStop = false;
        _animation.Paint += DrawBorder;
        Controls.Add(_animation);

        UpdateRoundedRegion();
        Shown += async (_, _) =>
        {
            try
            {
                await LoadAssetsAsync();
            }
            catch (Exception exception)
            {
                MessageBox.Show($"MineDock could not start:\n{exception.Message}", "MineDock", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Application.Exit();
            }
        };
    }

    private async Task LoadAssetsAsync()
    {
        var displayTimer = Stopwatch.StartNew();
        await Task.Yield();

        if (!Directory.Exists(_assetsDirectory))
        {
            throw new DirectoryNotFoundException($"The assets folder '{_assetsDirectory}' was not found.");
        }

        var assetPaths = Directory.GetFiles(_assetsDirectory, "*", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (assetPaths.Length == 0)
        {
            throw new InvalidOperationException($"No assets were found in '{_assetsDirectory}'.");
        }

        foreach (var assetPath in assetPaths)
        {
            var assetBytes = await File.ReadAllBytesAsync(assetPath);
            var relativePath = Path.GetRelativePath(_assetsDirectory, assetPath);
            _loadedAssets[relativePath] = assetBytes;

            if (string.Equals(relativePath, Path.Combine("Img", "loading-animation.gif"), StringComparison.OrdinalIgnoreCase))
            {
                _animationStream = new MemoryStream(assetBytes);
                _animation.Image = Image.FromStream(_animationStream);
            }
            else if (string.Equals(relativePath, Path.Combine("Img", "icon.ico"), StringComparison.OrdinalIgnoreCase))
            {
                _iconStream = new MemoryStream(assetBytes);
                _windowIcon = new Icon(_iconStream);
                Icon = _windowIcon;
            }
        }

        var remainingDisplayTime = TimeSpan.FromMilliseconds(MinDisplayMilliseconds) - displayTimer.Elapsed;
        if (remainingDisplayTime > TimeSpan.Zero)
        {
            await Task.Delay(remainingDisplayTime);
        }

        LoadingCompleted?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateRoundedRegion();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animation.Image?.Dispose();
            _animationStream?.Dispose();
            _windowIcon?.Dispose();
            _iconStream?.Dispose();
        }

        base.Dispose(disposing);
    }

    private static void DrawBorder(object? sender, PaintEventArgs e)
    {
        if (sender is not PictureBox pictureBox || pictureBox.ClientSize.Width < 4 || pictureBox.ClientSize.Height < 4)
        {
            return;
        }

        var bounds = new RectangleF(1, 1, pictureBox.ClientSize.Width - 2.5f, pictureBox.ClientSize.Height - 2.5f);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = UiTheme.Rounded(bounds, CornerRadius);
        using var pen = new Pen(Color.FromArgb(64, 69, 90), 1.2f);
        e.Graphics.DrawPath(pen, path);
    }

    private void UpdateRoundedRegion()
    {
        if (ClientSize.Width == 0 || ClientSize.Height == 0) return;
        using var path = UiTheme.Rounded(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), CornerRadius);
        var previous = Region;
        Region = new Region(path);
        previous?.Dispose();
    }
}

