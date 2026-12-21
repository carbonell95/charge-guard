using System.Drawing;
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
    /// <summary>Alternates the single tray icon between the face and the percentage.</summary>
    private readonly System.Windows.Forms.Timer _flip = new() { Interval = 3000 };
    private bool _showingNumber;
    private ControlStep? _lastStep;
    private readonly System.Windows.Forms.Timer _timer = new();
    private ChargeController _controller = null!;
    private List<BackendReport> _reports = [];
    private SynchronizationContext _ui = null!;

    private readonly ToolStripMenuItem _status = new() { Enabled = false };
    private readonly ToolStripMenuItem _backendLine = new() { Enabled = false };
    private readonly ToolStripMenuItem _modeLimit = new();
    private readonly ToolStripMenuItem _modeFull = new("Full charge once (then back to limit)");
    private readonly ToolStripMenuItem _modePaused = new("Pause limiting (charge to 100 %)");
    private readonly ToolStripMenuItem _modeAcOnly = new("AC only (stop charging, use the charger)");
    private readonly ToolStripMenuItem _stopMenu = new("Stop charging at");
    private readonly ToolStripMenuItem _resumeMenu = new("Resume charging at");
    private readonly ToolStripMenuItem _forceDischarge = new("Run on battery while plugged in") { CheckOnClick = true };
    private readonly ToolStripMenuItem _elevate = new("Restart as administrator");
    private readonly ToolStripMenuItem _hideWinIcon = new("Hide Windows battery icon while ChargeGuard runs");

    private Updater.Release? _pendingUpdate;
    private readonly ToolStripMenuItem _update = new("Check for updates");

    public TrayApp(bool afterUpdate = false)
    {
        BuildMenu(); // creating the menu installs the WinForms synchronization context
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        StartController();

        _icon.Visible = true;
        _icon.Icon = IconFactory.Logo;
        _icon.DoubleClick += (_, _) => ShowTips();
        _flip.Tick += (_, _) => { _showingNumber = !_showingNumber; UpdateIcon(); };
        ApplyIconStyle();
        _timer.Interval = _settings.PollSeconds * 1000;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        Tick();
        Log.Write($"started v{Updater.CurrentVersion} (admin={Admin.IsElevated}, backend={_controller.Backend.Id})");
        ApplyFirstRunDefaults();
        ApplyTaskbarPreferences();
        if (afterUpdate) Balloon("ChargeGuard updated", $"You are now on version {Updater.CurrentVersion}.");
        if (_settings.UpdateAvailableTag is string tag && Version.TryParse(tag.TrimStart('v'), out var v) && v > Updater.CurrentVersion)
            MarkUpdateAvailable(tag);
        else if (_settings.UpdateAvailableTag is not null) { _settings.UpdateAvailableTag = null; SettingsStore.Save(_settings); }
        _ = BackgroundUpdateCheckAsync();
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
        try { step = _controller.Step(ReadBattery()); }
        catch (Exception e)
        {
            Log.Write("step failed: " + e);
            _status.Text = "Error: " + e.Message;
            return;
        }

        if (!_settings.TrayIconsPinned && TrayIconPin.IsWindows11 && TrayIconPin.PromoteWin11(1))
        {
            _settings.TrayIconsPinned = true; // Windows 11 creates our entry a moment after the icon first appears
            SettingsStore.Save(_settings);
        }

        _ = BackgroundUpdateCheckAsync();
        _status.Text = step.Status;
        _icon.Text = Truncate("ChargeGuard: " + step.Status, 127);
        _lastStep = step;
        UpdateIcon();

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

    /// <summary>Starts or stops the face/number swap to match the settings.</summary>
    private void ApplyIconStyle()
    {
        _flip.Interval = Math.Clamp(_settings.IconSwapSeconds, 1, 60) * 1000;
        if (_settings.EffectiveIconStyle == TrayIconStyle.Alternate) _flip.Start();
        else { _flip.Stop(); _showingNumber = false; }
        UpdateIcon();
    }

    /// <summary>Face, number, or one then the other, depending on the chosen style.</summary>
    private void UpdateIcon()
    {
        if (_lastStep is not { } step) return;
        var style = _settings.EffectiveIconStyle;
        bool number = style == TrayIconStyle.Number || (style == TrayIconStyle.Alternate && _showingNumber);
        _icon.Icon = number && step.Snapshot.Percent is int pct
            ? IconFactory.Number(pct, step.Snapshot.Charging)
            : IconFactory.For(step.Snapshot, step.Decision);
    }

    // ---------------- menu ----------------

    private void BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(Header("Status"));
        menu.Items.Add(_status);
        menu.Items.Add(_backendLine);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Header("Charge mode"));

        _modeLimit.Click += (_, _) => SetMode(ChargeMode.Limit);
        _modeFull.Click += (_, _) => SetMode(ChargeMode.FullChargeOnce);
        _modePaused.Click += (_, _) => SetMode(ChargeMode.Paused);
        _modeAcOnly.Click += (_, _) =>
        {
            // Hold the battery where it is now; the firmware then runs the laptop from the charger.
            _settings.HoldAt = Math.Clamp(ReadBattery().Percent ?? _settings.StopAt, Math.Max(_settings.SafetyFloor, 20), 100);
            SetMode(ChargeMode.AcOnly);
        };
        menu.Items.AddRange([_modeLimit, _modeFull, _modeAcOnly, _modePaused]);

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
        var custom = new ToolStripMenuItem("Custom charge levels…");
        custom.Click += (_, _) => ShowCustomThresholds();
        _stopMenu.DropDownItems.Add(new ToolStripSeparator());
        _stopMenu.DropDownItems.Add(new ToolStripMenuItem("Custom…", null, (_, _) => ShowCustomThresholds()));
        _resumeMenu.DropDownItems.Add(new ToolStripSeparator());
        _resumeMenu.DropDownItems.Add(new ToolStripMenuItem("Custom…", null, (_, _) => ShowCustomThresholds()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Header("Charge levels"));
        menu.Items.AddRange([_stopMenu, _resumeMenu, custom]);

        _forceDischarge.Click += (_, _) =>
        {
            _controller.Backend.SetForceDischarge(_forceDischarge.Checked);
            Log.Write("force discharge " + _forceDischarge.Checked);
        };
        menu.Items.Add(_forceDischarge);
        menu.Items.Add(new ToolStripSeparator());

        var diagnostics = new ToolStripMenuItem("Diagnostics report…");
        diagnostics.Click += (_, _) => ShowDiagnostics();
        _update.Click += async (_, _) =>
        {
            if (_pendingUpdate is not null) await InstallUpdateAsync(_pendingUpdate);
            else await CheckForUpdatesAsync(silent: false);
        };
        var guide = new ToolStripMenuItem("User guide…");
        guide.Click += (_, _) => Process.Start(new ProcessStartInfo($"https://github.com/{Updater.Repo}/blob/main/docs/USER-GUIDE.md") { UseShellExecute = true });
        var tips = new ToolStripMenuItem("Tips and warnings…");
        tips.Click += (_, _) => ShowTips();
        var smcWrites = new ToolStripMenuItem("Allow experimental SMC writes (Mac)") { Checked = _settings.AllowExperimentalSmcWrites };
        smcWrites.Click += (_, _) => ToggleSmcWrites(smcWrites);
        var restore = new ToolStripMenuItem("Restore factory charging now");
        restore.Click += (_, _) => { _controller.Backend.RestoreDefaults(); SetMode(ChargeMode.Paused); };
        var autostart = new ToolStripMenuItem("Start with Windows (as administrator)") { Checked = AutoStart.IsEnabled };
        autostart.Click += (_, _) => { AutoStart.Set(!AutoStart.IsEnabled); autostart.Checked = AutoStart.IsEnabled; };
        menu.Opening += (_, _) => autostart.Checked = AutoStart.IsEnabled;
        _elevate.Click += (_, _) => { if (Admin.RestartElevated()) ExitThread(); };
        var about = new ToolStripMenuItem($"About ChargeGuard {Updater.CurrentVersion} ({(InstallInfo.IsInstalled ? "installed" : "portable")})");
        about.Click += (_, _) => Process.Start(new ProcessStartInfo($"https://github.com/{Updater.Repo}") { UseShellExecute = true });
        var openFolder = new ToolStripMenuItem("Open settings folder");
        openFolder.Click += (_, _) => Process.Start("explorer.exe", SettingsStore.Folder);
        var hideWinIcon = _hideWinIcon;
        hideWinIcon.Click += (_, _) =>
        {
            _settings.HideWindowsBatteryIcon = !_settings.HideWindowsBatteryIcon;
            hideWinIcon.Checked = _settings.HideWindowsBatteryIcon;
            SettingsStore.Save(_settings);
            SystemBatteryIcon.SetHidden(_settings.HideWindowsBatteryIcon);
        };
        var exit = new ToolStripMenuItem("Exit");
        // Only a deliberate Exit brings the Windows icon back. Sign-out, updates and restarts as admin keep it
        // hidden so Explorer is not restarted twice.
        exit.Click += (_, _) => { if (_settings.HideWindowsBatteryIcon) SystemBatteryIcon.SetHidden(false); ExitThread(); };

        // Tray icon: what it shows and how fast it swaps.
        var iconMenu = new ToolStripMenuItem("Change icon display");
        iconMenu.DropDown.ShowItemToolTips = true;
        var styles = new (TrayIconStyle style, string text, string tip)[]
        {
            (TrayIconStyle.Alternate, "Alternate face and percentage", "Switch between the battery face and the number."),
            (TrayIconStyle.Face, "Battery face only", "Always show the battery with its face."),
            (TrayIconStyle.Number, "Percentage only", "Always show the number."),
        };
        var speedMenu = new ToolStripMenuItem("Swap speed");
        foreach (var (style, text, tip) in styles)
        {
            var item = new ToolStripMenuItem(text) { Tag = style, ToolTipText = tip };
            item.Click += (_, _) => { _settings.IconStyle = style; SettingsStore.Save(_settings); ApplyIconStyle(); };
            iconMenu.DropDownItems.Add(item);
        }
        foreach (var sec in new[] { 1, 2, 3, 5, 10 })
        {
            var item = new ToolStripMenuItem(sec == 1 ? "Every second" : $"Every {sec} seconds") { Tag = sec };
            item.Click += (_, _) => { _settings.IconSwapSeconds = sec; SettingsStore.Save(_settings); ApplyIconStyle(); };
            speedMenu.DropDownItems.Add(item);
        }
        iconMenu.DropDownItems.Add(new ToolStripSeparator());
        iconMenu.DropDownItems.Add(speedMenu);
        iconMenu.DropDownOpening += (_, _) =>
        {
            foreach (var i in iconMenu.DropDownItems.OfType<ToolStripMenuItem>().Where(i => i.Tag is TrayIconStyle))
                i.Checked = (TrayIconStyle)i.Tag! == _settings.EffectiveIconStyle;
            foreach (var i in speedMenu.DropDownItems.OfType<ToolStripMenuItem>())
                i.Checked = (int)i.Tag! == _settings.IconSwapSeconds;
            speedMenu.Enabled = _settings.EffectiveIconStyle == TrayIconStyle.Alternate;
        };

        // Descriptions shown when the mouse rests on an item.
        menu.ShowItemToolTips = true;
        _stopMenu.DropDown.ShowItemToolTips = _resumeMenu.DropDown.ShowItemToolTips = true;
        _status.ToolTipText = "Current battery level, whether it is charging, the mode and how charging is controlled.";
        _backendLine.ToolTipText = "The method ChargeGuard uses on this laptop to control charging.";
        _modeLimit.ToolTipText = "Normal mode: keep the battery at the levels chosen under Charge levels.";
        _modeFull.ToolTipText = "Charge to 100 % one time (for a trip), then go back to the limit by itself.";
        _modeAcOnly.ToolTipText = "Stop charging at the current level and run the laptop from the charger, so the battery just rests. Choose Limit to go back.";
        _modePaused.ToolTipText = "Switch the limit off: the battery charges to 100 % until you choose Limit again.";
        _stopMenu.ToolTipText = "Battery level at which charging stops. 80 % is the recommended default.";
        _resumeMenu.ToolTipText = "Battery level at which charging starts again.";
        custom.ToolTipText = "Type any stop and resume levels instead of the presets.";
        _forceDischarge.ToolTipText = "Use the battery even with the charger connected (only on laptops that support it).";
        autostart.ToolTipText = "Start ChargeGuard when you sign in, with the rights it needs to talk to the firmware.";
        hideWinIcon.ToolTipText = "Hide the Windows battery icon so only ChargeGuard's percentage shows. It comes back on Exit or uninstall.";
        iconMenu.ToolTipText = "Choose whether the icon shows the battery face, the percentage or both in turn, and how fast it switches.";
        speedMenu.ToolTipText = "How long each picture stays before switching (only when alternating).";
        smcWrites.ToolTipText = "Mac only: let ChargeGuard write the charge limit into the SMC. Needed once on Boot Camp Macs.";
        restore.ToolTipText = "Put the firmware back to charging to 100 % and pause limiting.";
        _elevate.ToolTipText = "Restart ChargeGuard with administrator rights so it can control charging.";
        _update.ToolTipText = "Look for a new version on GitHub. A red dot means one is ready to install.";
        guide.ToolTipText = "Open the user guide in your browser.";
        diagnostics.ToolTipText = "Create a text report of this laptop and what ChargeGuard found. Attach it when asking for help.";
        tips.ToolTipText = "Battery-care advice for your current situation.";
        openFolder.ToolTipText = "Open the folder with ChargeGuard's settings, log and reports.";
        about.ToolTipText = "Open ChargeGuard's page on GitHub.";
        exit.ToolTipText = "Close ChargeGuard. Firmware limits stay active; the Windows battery icon comes back.";

        menu.Items.Add(Header("Settings"));
        menu.Items.AddRange([autostart, hideWinIcon, iconMenu, smcWrites, restore, _elevate]);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Header("Help and updates"));
        menu.Items.AddRange([_update, guide, diagnostics, tips, openFolder, about, new ToolStripSeparator(), exit]);
        menu.Opening += (_, _) => RefreshChecks();
        _icon.ContextMenuStrip = menu;
        RefreshChecks();
    }

    /// <summary>A non-clickable section title in the tray menu.</summary>
    private static ToolStripLabel Header(string text) => new(text.ToUpperInvariant())
    {
        Font = new Font(SystemFonts.MenuFont ?? Control.DefaultFont, FontStyle.Bold),
        ForeColor = Color.FromArgb(30, 120, 10),
        Padding = new Padding(0, 2, 0, 0),
    };

    private void RefreshChecks()
    {
        bool manual = _controller?.Backend.Capabilities.HasFlag(BackendCapabilities.NotifyOnly) ?? false;
        int resume = manual ? _settings.ManualResumeAt : _settings.ResumeAt;
        var caps = _controller?.Backend.Capabilities ?? BackendCapabilities.None;
        // Firmware that only takes a stop level (Apple BCLM, ASUS, Lenovo, HP) decides on its own when to resume.
        bool firmwareResume = caps.HasFlag(BackendCapabilities.FirmwareStopThreshold) && !caps.HasFlag(BackendCapabilities.FirmwareStartThreshold);
        _modeLimit.Text = "Limit (adjusted by Charge Levels below)";
        _resumeMenu.Visible = !firmwareResume;
        _modeLimit.Checked = _settings.Mode == ChargeMode.Limit;
        _hideWinIcon.Checked = _settings.HideWindowsBatteryIcon;
        _modeFull.Checked = _settings.Mode == ChargeMode.FullChargeOnce;
        _modePaused.Checked = _settings.Mode == ChargeMode.Paused;
        _modeAcOnly.Checked = _settings.Mode == ChargeMode.AcOnly;
        _modeAcOnly.Text = _settings.Mode == ChargeMode.AcOnly
            ? $"AC only (holding at {_settings.HoldAt} %, using the charger)"
            : "AC only (stop charging, use the charger)";
        // Needs a laptop whose charging ChargeGuard can actually stop.
        _modeAcOnly.Visible = !(caps.HasFlag(BackendCapabilities.NotifyOnly) || caps == BackendCapabilities.None);
        foreach (var i in _stopMenu.DropDownItems.OfType<ToolStripMenuItem>().Where(i => i.Tag is int))
            i.Checked = (int)i.Tag! == _settings.StopAt;
        foreach (var i in _resumeMenu.DropDownItems.OfType<ToolStripMenuItem>().Where(i => i.Tag is int))
            i.Checked = (int)i.Tag! == resume;
        _stopMenu.Text = $"Stop charging at ({_settings.StopAt} %)";
        _resumeMenu.Text = $"Resume charging at ({resume} %)";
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
        if (stop is not null) _settings.SetStop(stop.Value);
        if (resume is not null) _settings.SetResume(resume.Value, manual);
        SettingsStore.Save(_settings);
        Log.Write($"thresholds stop={_settings.StopAt} resume={_settings.ResumeAt} manualResume={_settings.ManualResumeAt}");
        Tick();
    }

    private void ShowCustomThresholds()
    {
        var caps = _controller.Backend.Capabilities;
        bool manual = caps.HasFlag(BackendCapabilities.NotifyOnly);
        bool firmwareResume = caps.HasFlag(BackendCapabilities.FirmwareStopThreshold) && !caps.HasFlag(BackendCapabilities.FirmwareStartThreshold);
        using var f = new CustomThresholdsForm(_settings.StopAt, manual ? _settings.ManualResumeAt : _settings.ResumeAt, manual, firmwareResume);
        if (f.ShowDialog() != DialogResult.OK) return;
        _settings.SetStop(f.StopAt);
        if (!firmwareResume) _settings.SetResume(f.ResumeAt, manual);
        SettingsStore.Save(_settings);
        Log.Write($"custom thresholds stop={_settings.StopAt} resume={_settings.ResumeAt} manualResume={_settings.ManualResumeAt}");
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

    /// <summary>Windows battery status, with the percentage taken from the battery gauge when the backend can read it.</summary>
    private BatterySnapshot ReadBattery()
    {
        var snap = BatteryReader.Read();
        return _controller?.Backend is IBatteryGauge gauge ? snap.WithGauge(gauge.ReadGaugePercent()) : snap;
    }

    private void RestartController()
    {
        _controller.Shutdown();
        _controller.Backend.Dispose();
        StartController();
    }

    private void ShowTips()
    {
        var snap = ReadBattery();
        var sb = new StringBuilder();
        foreach (var t in Tips.Contextual(snap, _settings, _controller.Backend.Capabilities)) sb.AppendLine("⚠ " + t).AppendLine();
        foreach (var t in Tips.General) sb.AppendLine("• " + t).AppendLine();
        MessageBox.Show(sb.ToString(), "ChargeGuard – tips and warnings");
    }

    private async void ShowDiagnostics()
    {
        using var form = new ProgressForm("Diagnostics report");
        form.Show();
        var progress = form.Reporter;
        _timer.Stop(); // the report reads the SMC; keep the regular status reads out of its way
        try
        {
            string text = await Task.Run(() => BuildDiagnostics(progress));
            progress.Report(new("Saving and opening the report…", 100));
            string path = Path.Combine(SettingsStore.Folder, $"diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            Directory.CreateDirectory(SettingsStore.Folder);
            await File.WriteAllTextAsync(path, text);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Log.Write("diagnostics failed: " + e);
            form.Close();
            MessageBox.Show("Could not create the diagnostics report:\n" + e.Message, "ChargeGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { _timer.Start(); }
    }

    private string BuildDiagnostics(IProgress<ProgressStep> progress)
    {
        progress.Report(new("Reading computer and battery information…", 5));
        var sb = new StringBuilder();
        sb.AppendLine($"ChargeGuard {Application.ProductVersion}  {DateTime.Now}");
        sb.AppendLine("(Backend sections below were read at start-up, before ChargeGuard wrote anything.)");
        sb.AppendLine($"Machine: {MachineInfo.Describe()}");
        sb.AppendLine($"Apple hints: ACPI APP0001={RegKeyExists(@"SYSTEM\CurrentControlSet\Enum\ACPI\APP0001")}, " +
                      $"MacHALDriver={RegKeyExists(@"SYSTEM\CurrentControlSet\Services\MacHALDriver")}, " +
                      $"PawnIO installed={PawnIoSmcTransport.FindPawnIoDir() is not null}, AppleSmcIo.bin={File.Exists(PawnIoSmcTransport.ModulePath)}");
        sb.AppendLine($"Windows: {Environment.OSVersion}  admin={Admin.IsElevated}");
        if (!Admin.IsElevated)
            sb.AppendLine("NOTE: not running as administrator. Use 'Restart as administrator' in the tray menu and run the report again.");
        sb.AppendLine($"Battery: {ReadBattery()}");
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
            progress.Report(new("Reading live values from the Apple SMC…", 15));
            using var probe = new AppleSmcBackend(new ChargeSettings());
            var live = probe.Probe();
            if (live.Details.Count > 1)
            {
                sb.AppendLine().AppendLine("== Live SMC values (read now)");
                foreach (var d in live.Details) sb.AppendLine("   " + d);
                sb.AppendLine().AppendLine("== Full SMC key list (read-only)");
                uint total = Math.Max(1, probe.KeyCount);
                int i = 0;
                foreach (var line in probe.DumpAllKeys())
                {
                    sb.AppendLine("   " + line);
                    if (++i % 10 == 0)
                        progress.Report(new($"Listing SMC keys ({i} of {total})…", 20 + (int)(75L * i / total)));
                }
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Hides Windows' battery icon (if chosen) and, once, puts ChargeGuard's icon next to Wi-Fi.
    /// Both need Explorer to restart on Windows 10, so they share a single restart.
    /// </summary>
    private void ApplyTaskbarPreferences()
    {
        try
        {
            bool hide = _settings.HideWindowsBatteryIcon && !SystemBatteryIcon.IsHidden;
            bool pin = false;
            if (!_settings.TrayIconsPinned)
            {
                if (TrayIconPin.IsWindows11) _settings.TrayIconsPinned = TrayIconPin.PromoteWin11(1);
                else
                {
                    var state = TrayIconPin.Win10State(1);
                    if (state == true) _settings.TrayIconsPinned = true;
                    pin = state == false;
                }
            }
            if (hide || pin)
            {
                if (hide) SystemBatteryIcon.WritePolicy(true);
                SystemBatteryIcon.RestartExplorer(() => { if (pin) _settings.TrayIconsPinned = TrayIconPin.PinWin10(); });
            }
            SettingsStore.Save(_settings);
        }
        catch (Exception e) { Log.Write("taskbar preferences failed: " + e.Message); }
    }

    /// <summary>
    /// Start with Windows is on by default. The installer creates the logon task itself (checked by
    /// default, so a user who unticks it is respected); the portable copy enables it on first run.
    /// </summary>
    private void ApplyFirstRunDefaults()
    {
        if (!_settings.HideIconDefaultApplied)
        {
            // Hiding the Windows battery icon became the default in 0.4.4, also for existing users.
            _settings.HideWindowsBatteryIcon = true;
            _settings.HideIconDefaultApplied = true;
            SettingsStore.Save(_settings);
        }
        if (_settings.FirstRunDone) return;
        try
        {
            if (!InstallInfo.IsInstalled && !AutoStart.IsEnabled)
            {
                AutoStart.Set(true);
                Log.Write("first run: start with Windows enabled");
            }
        }
        catch (Exception e) { Log.Write("first run autostart failed: " + e.Message); }
        _settings.FirstRunDone = true;
        SettingsStore.Save(_settings);
    }

    private bool _checking;
    private DateTime _nextRetryUtc;

    /// <summary>
    /// Discreet check at most once every 30 days, no notification; a red dot marks the menu item.
    /// Each check is one small HTTPS request to GitHub (a few KB).
    /// </summary>
    private async Task BackgroundUpdateCheckAsync()
    {
        if (_checking || _pendingUpdate is not null || DateTime.UtcNow < _nextRetryUtc) return;
        if (_settings.LastUpdateCheckUtc is DateTime last && DateTime.UtcNow - last < TimeSpan.FromDays(30)) return;
        _checking = true;
        try
        {
            var r = await Updater.CheckAsync();
            _settings.LastUpdateCheckUtc = DateTime.UtcNow;
            if (r is not null) { _pendingUpdate = r; MarkUpdateAvailable(r.Tag); }
            SettingsStore.Save(_settings);
        }
        catch (Exception e)
        {
            Log.Write("monthly update check failed: " + e.Message);
            _nextRetryUtc = DateTime.UtcNow.AddHours(6); // offline or GitHub unreachable: try again later
        }
        finally { _checking = false; }
    }

    /// <summary>Red dot and bold text on the update item, remembered until the update is installed.</summary>
    private void MarkUpdateAvailable(string tag)
    {
        _update.Text = $"Install update {tag}…";
        _update.Font = new Font(_update.Font, FontStyle.Bold);
        _update.Image = RedDot();
        if (_settings.UpdateAvailableTag != tag) { _settings.UpdateAvailableTag = tag; SettingsStore.Save(_settings); }
    }

    private static Bitmap RedDot()
    {
        var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var b = new SolidBrush(Color.FromArgb(230, 30, 30));
        g.FillEllipse(b, 3, 3, 10, 10);
        return bmp;
    }

    private async Task CheckForUpdatesAsync(bool silent)
    {
        ProgressForm? form = null;
        if (!silent)
        {
            form = new ProgressForm("Checking for updates");
            form.Show();
            form.Reporter.Report(new("Asking GitHub for the latest version…"));
        }
        try
        {
            var r = await Updater.CheckAsync();
            form?.Close();
            _settings.LastUpdateCheckUtc = DateTime.UtcNow;
            SettingsStore.Save(_settings);
            if (r is null)
            {
                if (!silent) MessageBox.Show($"You have the latest version ({Updater.CurrentVersion}).", "ChargeGuard");
                return;
            }
            _pendingUpdate = r;
            MarkUpdateAvailable(r.Tag);
            if (!silent) await InstallUpdateAsync(r);
        }
        catch (Exception e)
        {
            form?.Close();
            Log.Write("update check failed: " + e.Message);
            if (!silent) MessageBox.Show("Could not check for updates:\n" + e.Message, "ChargeGuard");
        }
    }

    private async Task InstallUpdateAsync(Updater.Release r)
    {
        string notes = r.Notes;
        int guide = notes.IndexOf("## Which file do I need?", StringComparison.Ordinal);
        if (guide > 0) notes = notes[..guide].TrimEnd('-', ' ', '\r', '\n'); // the download guide is for the web page only
        if (notes.Length > 800) notes = notes[..800] + "…";
        var answer = MessageBox.Show(
            $"Install ChargeGuard {r.Tag}? (you have {Updater.CurrentVersion})\n\n{notes}\n\nChargeGuard will restart.",
            "ChargeGuard update", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (answer != DialogResult.Yes) return;
        try
        {
            _update.Enabled = false;
            _update.Text = "Downloading update…";
            using var form = new ProgressForm($"Updating to {r.Tag}");
            form.Show();
            try
            {
                await Updater.InstallAsync(r, form.Reporter);
                await Task.Delay(1500); // let the last step be read before the window closes
            }
            finally { form.Close(); }
            ExitThread();
        }
        catch (Exception e)
        {
            Log.Write("update failed: " + e);
            _update.Enabled = true;
            _update.Text = $"Install update {r.Tag}…";
            MessageBox.Show("The update failed and nothing was changed:\n" + e.Message, "ChargeGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static bool RegKeyExists(string path)
    {
        try { using var k = Registry.LocalMachine.OpenSubKey(path); return k is not null; }
        catch { return false; }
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
        _flip.Stop();
        Log.Write("exit");
        base.ExitThreadCore();
    }
}
