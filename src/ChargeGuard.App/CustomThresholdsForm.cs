using ChargeGuard.Core;

namespace ChargeGuard.App;

/// <summary>Small dialog to type any stop/resume level instead of the presets.</summary>
internal sealed class CustomThresholdsForm : Form
{
    private readonly NumericUpDown _stop = new() { Minimum = 50, Maximum = 100, Width = 70 };
    private readonly NumericUpDown _resume = new() { Minimum = 20, Maximum = 95, Width = 70 };
    private readonly Label _hint = new() { AutoSize = true, MaximumSize = new Size(320, 0) };

    public int StopAt => (int)_stop.Value;
    public int ResumeAt => (int)_resume.Value;

    public CustomThresholdsForm(int stop, int resume, bool manual, bool firmwareDecidesResume)
    {
        Text = "ChargeGuard – custom charge levels";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);
        Icon = IconFactory.Logo;

        _stop.Value = Math.Clamp(stop, 50, 100);
        _resume.Value = Math.Clamp(resume, 20, 95);

        string resumeLabel = manual ? "Remind me to plug in at (%)" : "Resume charging at (%)";
        _hint.Text = firmwareDecidesResume
            ? "On this laptop the firmware decides when charging resumes; only the stop level is used."
            : $"The two levels must be at least {ChargeSettings.MinGap} points apart.";
        if (firmwareDecidesResume) _resume.Enabled = false;

        var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        AcceptButton = ok;
        CancelButton = cancel;
        ok.Click += (_, _) =>
        {
            if (!firmwareDecidesResume && StopAt - ResumeAt < ChargeSettings.MinGap)
            {
                MessageBox.Show(this, $"Stop must be at least {ChargeSettings.MinGap} points above resume.", Text);
                DialogResult = DialogResult.None;
            }
        };

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        grid.Controls.Add(new Label { Text = "Stop charging at (%)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        grid.Controls.Add(_stop, 1, 0);
        grid.Controls.Add(new Label { Text = resumeLabel, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        grid.Controls.Add(_resume, 1, 1);
        grid.Controls.Add(_hint, 0, 2);
        grid.SetColumnSpan(_hint, 2);
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([cancel, ok]);
        grid.Controls.Add(buttons, 0, 3);
        grid.SetColumnSpan(buttons, 2);
        Controls.Add(grid);
    }
}
