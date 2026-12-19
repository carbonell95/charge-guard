using System.Diagnostics;
using System.Text;
using ChargeGuard.App.Backends;
using ChargeGuard.App.Platform;
using ChargeGuard.Core;
using Microsoft.Win32;

namespace ChargeGuard.App;

/// <summary>Notification-area app: no main window, everything is in the tray menu.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private readonly ChargeSettings _settings = SettingsStore.Load();
    private readonly NotifyIcon _icon = new();
    private readonly System.Windows.Forms.Timer _timer = new();
    private ChargeController _controller = null!;
    private List<BackendReport> _reports = [];
    private SynchronizationContext _ui = null!;

    private readonly ToolStripMenuItem _status = new() { Enabled = false };
    private readonly ToolStripMenuItem _backendLine = new() { Enabled = false };
    private readonly ToolStripMenuItem _modeLimit = new();
    private readonly ToolStripMenuItem _modeFull = new("Full charge once (then back to limit)");
    private readonly ToolStripMenuItem _modePaused = new("Pause limiting (charge to 100 %)");
    private readonly ToolStripMenuItem _stopMenu = new("Stop charging at");
    private readonly ToolStripMenuItem _resumeMenu = new("Resume charging at");
    private readonly ToolStripMenuItem _forceDischarge = new("Run on battery while plugged in") { CheckOnClick = true };
    private readonly ToolStripMenuItem _elevate = new("Restart as administrator");

    public TrayApp()
    {
        BuildMenu(); // creating the menu installs the WinForms synchronization context
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        StartController();

        _icon.Visible = true;
        _icon.DoubleClick += (_, _) => ShowTips();
        _timer.Interval = _settings.PollSeconds * 1000;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        Tick();
        Log.Write($"started (admin={Admin.IsElevated}, backend={_controller.Backend.Id})");
    }

    private void StartController()
    {
        var (backend, reports) = BackendSelector.Select(_settings);
        _reports = reports;
        _controller = new ChargeController(backend, _settings);
        _controller.FullChargeCompleted += () =>
        {
            SettingsStore.Save(_settings);
            Balloon("Full charge reached", $"Back to the {_settings.StopAt} % limit.");
        };
        _backendLine.Text = "Control: " + backend.DisplayName;
        _forceDischarge.Visible = backend.Capabilities.HasFlag(BackendCapabilities.ForceDischarge);
        _elevate.Visible = !Admin.IsElevated;
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.StatusChange) _ui.Post(_ => Tick(), null);
        // After sleep the SMC/firmware may have lost what we wrote: probe and re-apply.
        if (e.Mode == PowerModes.Resume) _ui.Post(_ => { RestartController(); Tick(); }, null);
    }

    private void Tick()
    {
        ControlStep step;
        try { step = _controller.Step(BatteryReader.Read()); }
        catch (Exception e)
        {
            Log.Write("step failed: " + e);
            _status.Text = "Error: " + e.Message;
            return;
        }

        _status.Text = step.Status;
        _icon.Text = Truncate("ChargeGuard: " + step.Status, 127);
        _icon.Icon = IconFactory.For(step.Snapshot, step.Decision);

        switch (step.Prompt)
        {
            case UserPrompt.Unplug:
                Balloon("Unplug the charger", $"Battery at {step.Snapshot.Percent} %. Unplug now to keep it at or below {_settings.StopAt} %.");
                break;
            case UserPrompt.PlugIn:
                Balloon("Plug in the charger",
                    _settings.Mode == ChargeMode.FullChargeOnce
                        ? "Full charge requested: plug in the charger."
                        : $"Battery at {step.Snapshot.Percent} %. Plug in to charge back up to {_settings.StopAt} %.");
                break;
        }
    }

    // ---------------- menu ----------------

    private void BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(_status);
        menu.Items.Add(_backendLine);
        menu.Items.Add(new ToolStripSeparator());

        _modeLimit.Click += (_, _) => SetMode(ChargeMode.Limit);
        _modeFull.Click += (_, _) => SetMode(ChargeMode.FullChargeOnce);
        _modePaused.Click += (_, _) => SetMode(ChargeMode.Paused);
        menu.Items.AddRange([_modeLimit, _modeFull, _modePaused]);

        foreach (var v in new[] { 60, 70, 80, 85, 90, 100 })
        {
            var item = new ToolStripMenuItem($"{v} %") { Tag = v };
            item.Click += (_, _) => SetThresholds(v, null);
            _stopMenu.DropDownItems.Add(item);
        }
        foreach (var v in new[] { 30, 40, 45, 50, 60, 70, 75 })
        {
            var item = new ToolStripMenuItem($"{v} %") { Tag = v };
            item.Click += (_, _) => SetThresholds(null, v);
            _resumeMenu.DropDownItems.Add(item);
        }
        menu.Items.AddRange([_stopMenu, _resumeMenu]);

        _forceDischarge.Click += (_, _) =>
        {
            _controller.Backend.SetForceDischarge(_forceDischarge.Checked);
            Log.Write("force discharge " + _forceDischarge.Checked);
        };
        menu.Items.Add(_forceDischarge);
        menu.Items.Add(new ToolStripSeparator());

        var diagnostics = new ToolStripMenuItem("Diagnostics report…");
        diagnostics.Click += (_, _) => ShowDiagnostics();
        var tips = new ToolStripMenuItem("Tips and warnings…");
        tips.Click += (_, _) => ShowTips();
        var smcWrites = new ToolStripMenuItem("Allow experimental SMC writes (Mac)") { Checked = _settings.AllowExperimentalSmcWrites };
        smcWrites.Click += (_, _) => ToggleSmcWrites(smcWrites);
        var restore = new ToolStripMenuItem("Restore factory charging now");
        restore.Click += (_, _) => { _controller.Backend.RestoreDefaults(); SetMode(ChargeMode.Paused); };
        var autostart = new ToolStripMenuItem("Start with Windows") { Checked = AutoStart.IsEnabled };
        autostart.Click += (_, _) => { AutoStart.Set(!AutoStart.IsEnabled); autostart.Checked = AutoStart.IsEnabled; };
        _elevate.Click += (_, _) => { if (Admin.RestartElevated()) ExitThread(); };
        var openFolder = new ToolStripMenuItem("Open settings folder");
        openFolder.Click += (_, _) => Process.Start("explorer.exe", SettingsStore.Folder);
        var exit = new ToolStripMenuItem("Exit");
        exit.Click += (_, _) => ExitThread();

        menu.Items.AddRange([diagnostics, tips, smcWrites, restore, autostart, _elevate, openFolder, new ToolStripSeparator(), exit]);
        menu.Opening += (_, _) => RefreshChecks();
        _icon.ContextMenuStrip = menu;
        RefreshChecks();
    }

    private void RefreshChecks()
    {
        bool manual = _controller?.Backend.Capabilities.HasFlag(BackendCapabilities.NotifyOnly) ?? false;
        int resume = manual ? _settings.ManualResumeAt : _settings.ResumeAt;
        _modeLimit.Text = $"Limit: keep between {resume} % and {_settings.StopAt} %";
        _modeLimit.Checked = _settings.Mode == ChargeMode.Limit;
        _modeFull.Checked = _settings.Mode == ChargeMode.FullChargeOnce;
        _modePaused.Checked = _settings.Mode == ChargeMode.Paused;
        foreach (ToolStripMenuItem i in _stopMenu.DropDownItems) i.Checked = (int)i.Tag! == _settings.StopAt;
        foreach (ToolStripMenuItem i in _resumeMenu.DropDownItems) i.Checked = (int)i.Tag! == resume;
    }

    private void SetMode(ChargeMode mode)
    {
        _settings.Mode = mode;
        SettingsStore.Save(_settings);
        Tick();
    }

    private void SetThresholds(int? stop, int? resume)
    {
        bool manual = _controller.Backend.Capabilities.HasFlag(BackendCapabilities.NotifyOnly);
        var trial = new ChargeSettings
        {
            StopAt = stop ?? _settings.StopAt,
            ResumeAt = !manual && resume is not null ? resume.Value : _settings.ResumeAt,
            ManualResumeAt = manual && resume is not null ? resume.Value : _settings.ManualResumeAt,
            SafetyFloor = _settings.SafetyFloor,
            PollSeconds = _settings.PollSeconds,
        };
        var errors = trial.Validate();
        if (errors.Count > 0)
        {
            MessageBox.Show(string.Join(Environment.NewLine, errors), "ChargeGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _settings.StopAt = trial.StopAt;
        _settings.ResumeAt = trial.ResumeAt;
        _settings.ManualResumeAt = trial.ManualResumeAt;
        SettingsStore.Save(_settings);
        Tick();
    }

    private void ToggleSmcWrites(ToolStripMenuItem item)
    {
        if (!_settings.AllowExperimentalSmcWrites)
        {
            var answer = MessageBox.Show(
                "This writes undocumented Apple SMC keys through a low-level driver.\n\n" +
                "• It may do nothing on your Mac, or behave unexpectedly.\n" +
                "• An SMC reset (shut down, then Shift+Ctrl+Option+Power) always undoes it.\n" +
                "• ChargeGuard re-enables charging when it exits.\n\n" +
                "Turn on experimental SMC writes?",
                "ChargeGuard – experimental", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
        }
        _controller.Shutdown();
        _settings.AllowExperimentalSmcWrites = !_settings.AllowExperimentalSmcWrites;
        item.Checked = _settings.AllowExperimentalSmcWrites;
        SettingsStore.Save(_settings);
        RestartController();
        Tick();
    }

    private void RestartController()
    {
        _controller.Shutdown();
        _controller.Backend.Dispose();
        StartController();
    }

    private void ShowTips()
    {
        var snap = BatteryReader.Read();
        var sb = new StringBuilder();
        foreach (var t in Tips.Contextual(snap, _settings, _controller.Backend.Capabilities)) sb.AppendLine("⚠ " + t).AppendLine();
        foreach (var t in Tips.General) sb.AppendLine("• " + t).AppendLine();
        MessageBox.Show(sb.ToString(), "ChargeGuard – tips and warnings");
    }

    private void ShowDiagnostics()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"ChargeGuard {Application.ProductVersion}  {DateTime.Now}");
        sb.AppendLine($"Machine: {MachineInfo.Describe()}");
        sb.AppendLine($"Windows: {Environment.OSVersion}  admin={Admin.IsElevated}");
        if (!Admin.IsElevated)
            sb.AppendLine("NOTE: not running as administrator. Use 'Restart as administrator' in the tray menu and run the report again.");
        sb.AppendLine($"Battery: {BatteryReader.Read()}");
        sb.AppendLine($"Active backend: {_controller.Backend.DisplayName} [{_controller.Backend.Capabilities}]");
        sb.AppendLine();
        foreach (var r in _reports)
        {
            sb.AppendLine($"== {r.Backend.DisplayName}: {(r.Result.Available ? "AVAILABLE" : "not available")}");
            sb.AppendLine("   " + r.Result.Summary);
            foreach (var d in r.Result.Details) sb.AppendLine("   " + d);
        }
        if (_controller.Backend is AppleSmcBackend || (MachineInfo.IsApple && Admin.IsElevated))
        {
            using var probe = new AppleSmcBackend(new ChargeSettings());
            if (probe.Probe().Details.Count > 1)
            {
                sb.AppendLine().AppendLine("== Full SMC key list (read-only)");
                foreach (var line in probe.DumpAllKeys()) sb.AppendLine("   " + line);
            }
        }
        string path = Path.Combine(SettingsStore.Folder, $"diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        Directory.CreateDirectory(SettingsStore.Folder);
        File.WriteAllText(path, sb.ToString());
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void Balloon(string title, string text)
    {
        _icon.BalloonTipTitle = title;
        _icon.BalloonTipText = text;
        _icon.ShowBalloonTip(10_000);
        Log.Write($"notify: {title} - {text}");
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    protected override void ExitThreadCore()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _timer.Stop();
        _controller.Shutdown();
        _controller.Backend.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        Log.Write("exit");
        base.ExitThreadCore();
    }
}
