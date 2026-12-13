using System;
using System.Drawing;
using System.Windows.Forms;

namespace WinWarn.Forms;

/// <summary>Alert threshold settings. Sizes itself to its contents so nothing gets cut off.</summary>
public class SettingsForm : Form
{
    private readonly NumericUpDown cpuUsageInput;
    private readonly NumericUpDown cpuTempInput;
    private readonly NumericUpDown gpuUsageInput;
    private readonly NumericUpDown gpuTempInput;

    public event EventHandler<AppSettings>? SettingsSaved;

    public SettingsForm(AppSettings current)
    {
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        Text = "WinWarn - Settings";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);

        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 5,
            Location = new Point(16, 16)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        cpuUsageInput = AddRow(layout, 0, "CPU Usage Threshold (%):", current.CpuUsageThreshold, 100);
        cpuTempInput = AddRow(layout, 1, "CPU Temp Threshold (°C):", current.CpuTempThreshold, 120);
        gpuUsageInput = AddRow(layout, 2, "GPU Usage Threshold (%):", current.GpuUsageThreshold, 100);
        gpuTempInput = AddRow(layout, 3, "GPU Temp Threshold (°C):", current.GpuTempThreshold, 120);

        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 12, 0, 0)
        };

        var saveButton = new Button { Text = "Save", AutoSize = true, MinimumSize = new Size(80, 0) };
        saveButton.Click += SaveButton_Click;
        var cancelButton = new Button { Text = "Cancel", AutoSize = true, MinimumSize = new Size(80, 0) };
        cancelButton.Click += (s, e) => Close();

        buttons.Controls.Add(saveButton);
        buttons.Controls.Add(cancelButton);
        layout.Controls.Add(buttons, 0, 4);
        layout.SetColumnSpan(buttons, 2);

        AcceptButton = saveButton;
        CancelButton = cancelButton;

        Controls.Add(layout);
    }

    private static NumericUpDown AddRow(TableLayoutPanel layout, int row, string text, float value, int max)
    {
        layout.Controls.Add(new Label
        {
            Text = text,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 12, 6)
        }, 0, row);

        var input = new NumericUpDown
        {
            Minimum = 0,
            Maximum = max,
            Value = Math.Clamp((decimal)value, 0, max), // guard against odd values in settings.json
            Width = 80,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 3, 0, 3)
        };
        layout.Controls.Add(input, 1, row);
        return input;
    }

    private void SaveButton_Click(object? sender, EventArgs e)
    {
        SettingsSaved?.Invoke(this, new AppSettings
        {
            CpuUsageThreshold = (float)cpuUsageInput.Value,
            CpuTempThreshold = (float)cpuTempInput.Value,
            GpuUsageThreshold = (float)gpuUsageInput.Value,
            GpuTempThreshold = (float)gpuTempInput.Value
        });
        Close();
    }
}
