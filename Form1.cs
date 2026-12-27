namespace MonitorMux;

public partial class Form1 : Form
{
    private List<MonitorEntry> _monitors = new();
    private readonly AppConfig _config = AppConfig.Load();

    private readonly bool _startInTray;
    private bool _initialVisibilitySuppressed;
    private bool _allowExit;
    private bool _loading;

    // Displays take a moment to answer DDC/CI after a hotplug or resume, so refresh is delayed.
    private readonly System.Windows.Forms.Timer _refreshTimer = new() { Interval = 3000 };

    private NotifyIcon _trayIcon = null!;
    private ToolStripMenuItem _startupMenuItem = null!;

    public Form1() : this(startInTray: false)
    {
    }

    public Form1(bool startInTray)
    {
        _startInTray = startInTray;

        InitializeComponent();
        SetupTrayIcon();

        _refreshTimer.Tick += (_, _) =>
        {
            _refreshTimer.Stop();
            RefreshMonitors();
        };

        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized)
                Hide();
        };

        FormClosing += (_, e) =>
        {
            if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            _config.Save();
            _refreshTimer.Dispose();
            foreach (var m in _monitors)
                MonitorControl.Release(m);
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        };

        btnRefresh.Click += (_, _) => RefreshMonitors();
        btnReadCurrent.Click += (_, _) => ReadCurrent();
        txtHdmi1Code.TextChanged += (_, _) => SaveCurrentProfile();
        txtHdmi2Code.TextChanged += (_, _) => SaveCurrentProfile();
        txtUsbcCode.TextChanged += (_, _) => SaveCurrentProfile();
        btnHdmi1.Click += (_, _) => SwitchTo(txtHdmi1Code);
        btnHdmi2.Click += (_, _) => SwitchTo(txtHdmi2Code);
        btnUsbc.Click += (_, _) => SwitchTo(txtUsbcCode);
        cmbMonitors.SelectedIndexChanged += (_, _) => OnSelectionChanged();

        // Done here rather than on Load, which never fires for a --tray start and would leave
        // the tray menu with no monitor to act on.
        RefreshMonitors();
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_DISPLAYCHANGE = 0x007E, WM_POWERBROADCAST = 0x0218, PBT_APMRESUMEAUTOMATIC = 0x12;

        if (m.Msg == WM_DISPLAYCHANGE || (m.Msg == WM_POWERBROADCAST && m.WParam == PBT_APMRESUMEAUTOMATIC))
        {
            _refreshTimer.Stop();
            _refreshTimer.Start();
        }

        base.WndProc(ref m);
    }

    // Standard trick to start with no visible window/taskbar flash when launched at logon:
    // Application.Run() shows the form via this override, which we redirect to stay hidden.
    // CreateControl() refuses to create the handle while Visible is still false, so the handle
    // would otherwise never exist — and a later BeginInvoke (e.g. from Program.cs restoring the
    // window on a second launch) throws on a control with no handle, taking down the whole
    // process. CreateHandle() forces the native window to exist without making it visible.
    protected override void SetVisibleCore(bool value)
    {
        if (_startInTray && !_initialVisibilitySuppressed)
        {
            _initialVisibilitySuppressed = true;
            if (!IsHandleCreated)
                CreateHandle();
            base.SetVisibleCore(false);
            return;
        }

        base.SetVisibleCore(value);
    }

    private void SetupTrayIcon()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => ShowFromTray());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Switch to HDMI 1", null, (_, _) => SwitchTo(txtHdmi1Code));
        menu.Items.Add("Switch to HDMI 2", null, (_, _) => SwitchTo(txtHdmi2Code));
        menu.Items.Add("Switch to USB-C / DP", null, (_, _) => SwitchTo(txtUsbcCode));
        menu.Items.Add("Read Current", null, (_, _) => ReadCurrent());
        menu.Items.Add(new ToolStripSeparator());

        _startupMenuItem = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = StartupManager.IsEnabled() };
        _startupMenuItem.Click += (_, _) => StartupManager.SetEnabled(_startupMenuItem.Checked);
        menu.Items.Add(_startupMenuItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());

        _trayIcon = new NotifyIcon
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application,
            Text = "MonitorMux",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowFromTray();
        };
    }

    private void ShowFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    // Entry point for a second launch attempt (e.g. a pinned taskbar icon) to ask this
    // already-running instance to restore its window. See Program.Main.
    public void RequestShow() => ShowFromTray();

    private void ExitApp()
    {
        _allowExit = true;
        Close();
    }

    private MonitorEntry? SelectedMonitor =>
        cmbMonitors.SelectedIndex >= 0 && cmbMonitors.SelectedIndex < _monitors.Count
            ? _monitors[cmbMonitors.SelectedIndex]
            : null;

    private void RefreshMonitors()
    {
        foreach (var m in _monitors)
            MonitorControl.Release(m);

        _monitors = MonitorControl.Enumerate();

        cmbMonitors.Items.Clear();
        foreach (var m in _monitors)
            cmbMonitors.Items.Add($"{m.FriendlyName} ({m.AdapterDeviceName}){(m.Responds ? "" : " - no DDC/CI reply")}");

        if (cmbMonitors.Items.Count > 0)
        {
            // Selecting programmatically must not overwrite the remembered choice, or unplugging
            // that monitor once would forget it.
            _loading = true;
            cmbMonitors.SelectedIndex = MonitorSelection.Pick(
                _monitors.Select(m => (KeyOf(m), m.Responds)).ToList(), _config.SelectedMonitor);
            _loading = false;
            LoadProfileForSelection();
        }
        else
        {
            lblCurrentValue.Text = "(none)";
            SetStatus("No DDC/CI-capable monitors found. Make sure DDC/CI is enabled in the monitor's OSD menu.", isError: true);
        }
    }

    private static string KeyOf(MonitorEntry m) => m.InstanceKey ?? m.FriendlyName;

    private void OnSelectionChanged()
    {
        var monitor = SelectedMonitor;
        if (_loading || monitor == null)
            return;

        _config.SelectedMonitor = KeyOf(monitor);
        SaveConfig();
        LoadProfileForSelection();
    }

    private void LoadProfileForSelection()
    {
        var monitor = SelectedMonitor;
        if (monitor == null)
            return;

        var profile = _config.GetProfile(KeyOf(monitor), monitor.FriendlyName);
        _loading = true;
        txtHdmi1Code.Text = InputCode.Format(profile.Hdmi1Code);
        txtHdmi2Code.Text = InputCode.Format(profile.Hdmi2Code);
        txtUsbcCode.Text = InputCode.Format(profile.UsbcCode);
        _loading = false;
        lblCurrentValue.Text = "(unread)";
    }

    private void ReadCurrent()
    {
        var monitor = SelectedMonitor;
        if (monitor == null)
        {
            Report("No monitor found.", isError: true);
            return;
        }

        if (MonitorControl.TryGetInputSource(monitor, out uint current, out uint max))
        {
            lblCurrentValue.Text = $"0x{current:X2} (max 0x{max:X2})";
            Report($"{monitor.FriendlyName}: current input code is 0x{current:X2}.", isError: false);
        }
        else
        {
            lblCurrentValue.Text = "(read failed)";
            Report($"Could not read {monitor.FriendlyName} (error 0x{MonitorControl.LastWin32Error:X8}). " +
                "Check that DDC/CI is on in the monitor's menu, and avoid docks, hubs and KVMs.", isError: true);
        }
    }

    private void SwitchTo(TextBox codeBox)
    {
        var monitor = SelectedMonitor;
        if (monitor == null)
        {
            Report("No monitor found.", isError: true);
            return;
        }

        if (!InputCode.TryParse(codeBox.Text, out uint code))
        {
            Report("Enter the code as hex from 0x01 to 0xFF, e.g. 0x11.", isError: true);
            return;
        }

        if (MonitorControl.TrySetInputSource(monitor, code))
        {
            // No balloon on success: the screen changing is the feedback.
            SetStatus($"Sent switch command (0x{code:X2}) to {monitor.FriendlyName}. If nothing changed, try another code.", isError: false);
        }
        else
        {
            Report($"Could not switch {monitor.FriendlyName} (error 0x{MonitorControl.LastWin32Error:X8}). " +
                "Check that DDC/CI is on in the monitor's menu, and avoid docks, hubs and KVMs.", isError: true);
        }
    }

    private void SaveCurrentProfile()
    {
        var monitor = SelectedMonitor;
        if (_loading || monitor == null)
            return;

        if (InputCode.TryParse(txtHdmi1Code.Text, out uint c1) && InputCode.TryParse(txtHdmi2Code.Text, out uint c2) && InputCode.TryParse(txtUsbcCode.Text, out uint c3))
        {
            _config.SetProfile(KeyOf(monitor), monitor.FriendlyName,
                new MonitorProfile { Hdmi1Code = (int)c1, Hdmi2Code = (int)c2, UsbcCode = (int)c3 });
            SaveConfig();
        }
    }

    private void SaveConfig()
    {
        if (!_config.Save())
            SetStatus("Could not save settings.", isError: true);
    }

    /// <summary>Status for a user action; shown as a tray balloon when the window is hidden.</summary>
    private void Report(string message, bool isError)
    {
        SetStatus(message, isError);
        if (!Visible)
            _trayIcon.ShowBalloonTip(5000, "MonitorMux", message, isError ? ToolTipIcon.Error : ToolTipIcon.Info);
    }

    private void SetStatus(string message, bool isError)
    {
        lblStatus.Text = message;
        lblStatus.ForeColor = isError ? Color.Firebrick : Color.DarkGreen;
    }
}
