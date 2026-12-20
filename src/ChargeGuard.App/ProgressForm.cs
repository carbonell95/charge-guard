namespace ChargeGuard.App;

/// <summary>One step of a long task: what is happening and, when known, how far it is (0-100).</summary>
internal readonly record struct ProgressStep(string Text, int? Percent = null);

/// <summary>Small always-on-top window that shows what ChargeGuard is doing (updates, diagnostics).</summary>
internal sealed class ProgressForm : Form
{
    private readonly Label _step = new() { AutoSize = true, MaximumSize = new Size(380, 0), Margin = new Padding(0, 0, 0, 8) };
    private readonly ProgressBar _bar = new() { Width = 380, Height = 18, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 30 };

    public ProgressForm(string title)
    {
        Text = "ChargeGuard – " + title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ControlBox = false; // nothing to cancel half-way; the window closes itself
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        ShowInTaskbar = true;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);
        Icon = IconFactory.Logo;

        var heading = new Label
        {
            Text = title, AutoSize = true, Font = new Font(Font.FontFamily, Font.Size + 2, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 6),
        };
        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        layout.Controls.AddRange([heading, _step, _bar]);
        Controls.Add(layout);
        _step.Text = "Starting…";
    }

    /// <summary>Progress reporter that updates this window from any thread.</summary>
    public IProgress<ProgressStep> Reporter => new Progress<ProgressStep>(Show);

    public void Show(ProgressStep s)
    {
        if (IsDisposed) return;
        _step.Text = s.Text;
        if (s.Percent is int p)
        {
            _bar.Style = ProgressBarStyle.Continuous;
            _bar.Value = Math.Clamp(p, 0, 100);
        }
        else _bar.Style = ProgressBarStyle.Marquee;
    }
}
