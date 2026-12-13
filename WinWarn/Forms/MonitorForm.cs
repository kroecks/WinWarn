using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace WinWarn.Forms;

/// <summary>Live view: current values on top, last 60 seconds graphed below.</summary>
public class MonitorForm : Form
{
    private static readonly Color Background = Color.FromArgb(30, 30, 30);
    private static readonly Color PanelBackground = Color.FromArgb(40, 40, 40);

    private readonly Label cpuUsageLabel;
    private readonly Label cpuTempLabel;
    private readonly Label gpuUsageLabel;
    private readonly Label gpuTempLabel;
    private readonly MetricGraphPanel graph;

    public MonitorForm()
    {
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        Text = "WinWarn - Monitor";
        Size = new Size(800, 550);
        MinimumSize = new Size(420, 380);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Background;

        // Root layout: values (auto height) / title (auto height) / graph (fills the rest)
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Current values
        var values = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 4,
            BackColor = PanelBackground,
            Padding = new Padding(15, 10, 15, 10),
            Margin = new Padding(0, 0, 0, 10)
        };
        values.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        values.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 4; i++)
            values.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        cpuUsageLabel = AddValueRow(values, 0, "CPU Usage:", "0%", Color.Cyan);
        cpuTempLabel = AddValueRow(values, 1, "CPU Temp:", "0°C", Color.Cyan);
        gpuUsageLabel = AddValueRow(values, 2, "GPU Usage:", "0%", Color.LightGreen);
        gpuTempLabel = AddValueRow(values, 3, "GPU Temp:", "0°C", Color.LightGreen);

        var title = new Label
        {
            Text = "Last 60 Seconds",
            Font = new Font("Segoe UI", 12, FontStyle.Bold),
            ForeColor = Color.White,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6)
        };

        graph = new MetricGraphPanel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };

        root.Controls.Add(values, 0, 0);
        root.Controls.Add(title, 0, 1);
        root.Controls.Add(graph, 0, 2);
        Controls.Add(root);
    }

    private static Label AddValueRow(TableLayoutPanel table, int row, string name, string initial, Color valueColor)
    {
        table.Controls.Add(new Label
        {
            Text = name,
            Font = new Font("Segoe UI", 11, FontStyle.Bold),
            ForeColor = Color.LightGray,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 3, 20, 3)
        }, 0, row);

        var value = new Label
        {
            Text = initial,
            Font = new Font("Consolas", 14, FontStyle.Regular),
            ForeColor = valueColor,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 3, 0, 3)
        };
        table.Controls.Add(value, 1, row);
        return value;
    }

    public void UpdateDisplay(MetricSnapshot? current, List<MetricSnapshot> history)
    {
        if (InvokeRequired)
        {
            Invoke(new Action(() => UpdateDisplay(current, history)));
            return;
        }

        if (current != null)
        {
            cpuUsageLabel.Text = $"{current.CpuUsage:F1}%";
            cpuTempLabel.Text = $"{current.CpuTemp:F1}°C";
            gpuUsageLabel.Text = $"{current.GpuUsage:F1}%";
            gpuTempLabel.Text = $"{current.GpuTemp:F1}°C";
        }

        graph.SetData(history);
    }
}
