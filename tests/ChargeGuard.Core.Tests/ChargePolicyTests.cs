using ChargeGuard.Core;

public class ChargePolicyTests
{
    private static BatterySnapshot At(int p, bool ac = true, bool charging = true) => new(p, ac, charging);

    [Fact]
    public void Defaults_are_80_stop_70_resume()
    {
        var s = new ChargeSettings();
        Assert.Equal(80, s.StopAt);
        Assert.Equal(70, s.ResumeAt);
        Assert.Empty(s.Validate());
    }

    [Fact]
    public void Hysteresis_cycle_stops_at_80_and_resumes_at_70()
    {
        var s = new ChargeSettings();
        var p = new ChargePolicy();
        Assert.Equal(ChargeDecision.Allow, p.Decide(At(60), s));
        Assert.Equal(ChargeDecision.Allow, p.Decide(At(79), s));
        Assert.Equal(ChargeDecision.Inhibit, p.Decide(At(80), s));
        // Inside the band the previous decision is kept: no flapping.
        Assert.Equal(ChargeDecision.Inhibit, p.Decide(At(78), s));
        Assert.Equal(ChargeDecision.Inhibit, p.Decide(At(71), s));
        Assert.Equal(ChargeDecision.Allow, p.Decide(At(70), s));
        Assert.Equal(ChargeDecision.Allow, p.Decide(At(75), s));
    }

    [Fact]
    public void Safety_floor_always_allows()
    {
        var s = new ChargeSettings { StopAt = 60, ResumeAt = 30, SafetyFloor = 30 };
        var p = new ChargePolicy();
        Assert.Equal(ChargeDecision.Allow, p.Decide(At(15), s));
    }

    [Fact]
    public void Paused_always_allows()
    {
        var s = new ChargeSettings { Mode = ChargeMode.Paused };
        Assert.Equal(ChargeDecision.Allow, new ChargePolicy().Decide(At(95), s));
    }

    [Fact]
    public void Full_charge_once_goes_to_100_then_back_to_limit()
    {
        var s = new ChargeSettings { Mode = ChargeMode.FullChargeOnce };
        var p = new ChargePolicy();
        bool done = false;
        p.FullChargeCompleted += () => done = true;

        Assert.Equal(ChargeDecision.Allow, p.Decide(At(85), s));
        Assert.Equal(ChargeDecision.Inhibit, p.Decide(At(100, charging: false), s));
        Assert.True(done);
        Assert.Equal(ChargeMode.Limit, s.Mode);
        // Stays held until it drains back to ResumeAt.
        Assert.Equal(ChargeDecision.Inhibit, p.Decide(At(90), s));
    }

    [Fact]
    public void No_battery_allows()
    {
        Assert.Equal(ChargeDecision.Allow, new ChargePolicy().Decide(new BatterySnapshot(null, true, false), new ChargeSettings()));
    }

    [Theory]
    [InlineData(80, 78)]
    [InlineData(45, 30)]
    [InlineData(101, 70)]
    public void Invalid_thresholds_are_rejected(int stop, int resume)
    {
        var s = new ChargeSettings { StopAt = stop, ResumeAt = resume };
        Assert.NotEmpty(s.Validate());
    }
}

public class NotifyOnlyBackendTests
{
    [Fact]
    public void Prompts_once_per_crossing()
    {
        var s = new ChargeSettings();
        var b = new NotifyOnlyBackend();
        Assert.Equal(UserPrompt.None, b.Evaluate(new(60, true, true), s));
        Assert.Equal(UserPrompt.Unplug, b.Evaluate(new(80, true, true), s));
        Assert.Equal(UserPrompt.None, b.Evaluate(new(81, true, true), s)); // no spam
        Assert.Equal(UserPrompt.None, b.Evaluate(new(70, false, false), s)); // unplugged, fine
        Assert.Equal(UserPrompt.PlugIn, b.Evaluate(new(45, false, false), s));
        Assert.Equal(UserPrompt.None, b.Evaluate(new(44, false, false), s));
    }
}

public class ControllerTests
{
    private sealed class FakeInhibit : IChargeBackend
    {
        public List<ChargeDecision> Applied { get; } = [];
        public bool Restored;
        public string Id => "fake";
        public string DisplayName => "Fake";
        public BackendCapabilities Capabilities => BackendCapabilities.ChargeInhibit;
        public ProbeResult Probe() => ProbeResult.Yes("ok");
        public void ApplyThresholds(int stopAt, int resumeAt) { }
        public void Apply(ChargeDecision d) => Applied.Add(d);
        public void SetForceDischarge(bool enabled) { }
        public void RestoreDefaults() => Restored = true;
        public void Dispose() { }
    }

    [Fact]
    public void Writes_to_hardware_only_on_change_and_restores_on_shutdown()
    {
        var b = new FakeInhibit();
        var c = new ChargeController(b, new ChargeSettings());
        foreach (var p in new[] { 60, 70, 80, 79, 75, 70, 72 })
            c.Step(new BatterySnapshot(p, true, true));
        Assert.Equal([ChargeDecision.Allow, ChargeDecision.Inhibit, ChargeDecision.Allow], b.Applied);
        c.Shutdown();
        Assert.True(b.Restored);
    }
}

public class ThresholdMenuTests
{
    [Theory]
    [InlineData(60)] [InlineData(70)] [InlineData(85)] [InlineData(100)]
    public void Any_stop_click_gives_valid_settings(int stop)
    {
        var s = new ChargeSettings();
        s.SetStop(stop);
        Assert.Equal(stop, s.StopAt);
        Assert.Empty(s.Validate());
    }

    [Theory]
    [InlineData(30, false)] [InlineData(75, false)] [InlineData(75, true)] [InlineData(50, true)]
    public void Any_resume_click_gives_valid_settings(int resume, bool manual)
    {
        var s = new ChargeSettings();
        s.SetResume(resume, manual);
        Assert.Empty(s.Validate());
    }
}

public class BatterySnapshotTests
{
    [Fact]
    public void GaugeReplacesPercentAndKeepsWindowsValue()
    {
        var s = new BatterySnapshot(69, true, false).WithGauge(80);
        Assert.Equal(80, s.Percent);
        Assert.Equal(69, s.WindowsPercent);
    }

    [Fact]
    public void MissingGaugeKeepsWindowsReading()
    {
        var s = new BatterySnapshot(69, true, false).WithGauge(null);
        Assert.Equal(69, s.Percent);
        Assert.Null(s.WindowsPercent);
    }
}

public class AcOnlyTests
{
    [Fact]
    public void AcOnlyNeverCharges()
    {
        var s = new ChargeSettings { Mode = ChargeMode.AcOnly, HoldAt = 55 };
        var p = new ChargePolicy();
        Assert.Equal(ChargeDecision.Inhibit, p.Decide(new BatterySnapshot(40, true, true), s));
        Assert.Equal(ChargeDecision.Inhibit, p.Decide(new BatterySnapshot(90, true, false), s));
    }

    [Fact]
    public void AcOnlyStillChargesBelowSafetyFloor()
    {
        var s = new ChargeSettings { Mode = ChargeMode.AcOnly, HoldAt = 55 };
        Assert.Equal(ChargeDecision.Allow, new ChargePolicy().Decide(new BatterySnapshot(15, true, false), s));
    }
}
