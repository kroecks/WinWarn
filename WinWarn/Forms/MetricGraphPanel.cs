using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace WinWarn.Forms;

/// <summary>
/// Line graph of the four metrics on a 0–100 scale. Shared by the live monitor and the
/// crash viewer. Redraws itself whenever it is resized.
/// </summary>
public class MetricGraphPanel : Panel
{
    private const float MaxValue = 100f;

    private static readonly (string Label, Color Color, Func<MetricSnapshot, float> Value)[] Series =
    {
        ("CPU %",  Color.Cyan,       s => s.CpuUsage),
        ("CPU °C", Color.Orange,     s => s.CpuTemp),
        ("GPU %",  Color.LightGreen, s => s.GpuUsage),
        ("GPU °C", Color.Yellow,     s => s.GpuTemp),
    };

    private List<MetricSnapshot> snapshots = new();

    /// <summary>Draw a red "CRASH" line at the right edge.</summary>
    public bool ShowCrashMarker { get; set; }

    /// <summary>Text shown when there is not enough data to draw.</summary>
    public string EmptyText { get; set; } = "Waiting for data…";

    public MetricGraphPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.FromArgb(40, 40, 40);
        BorderStyle = BorderStyle.FixedSingle;
    }

    public void SetData(IEnumerable<MetricSnapshot>? data)
    {
        snapshots = data?.ToList() ?? new List<MetricSnapshot>();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        const int left = 40, top = 28, right = 70, bottom = 24;
        var plot = new Rectangle(left, top,
            ClientSize.Width - left - right,
            ClientSize.Height - top - bottom);
        if (plot.Width < 20 || plot.Height < 20)
            return; // too small to draw anything useful

        using var font = new Font("Segoe UI", 8f);

        // Grid and Y-axis labels
        using (var gridPen = new Pen(Color.FromArgb(60, 60, 60), 1))
        {
            for (int i = 0; i <= 4; i++)
            {
                int y = plot.Top + plot.Height * i / 4;
                g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                g.DrawString((100 - i * 25).ToString(), font, Brushes.Gray, 5, y - 7);
            }
        }

        // Axes
        using (var axisPen = new Pen(Color.Gray, 1))
        {
            g.DrawLine(axisPen, plot.Left, plot.Top, plot.Left, plot.Bottom);
            g.DrawLine(axisPen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
        }

        // Legend
        for (int i = 0; i < Series.Length; i++)
        {
            using var brush = new SolidBrush(Series[i].Color);
            g.DrawString(Series[i].Label, font, brush, plot.Right + 10, plot.Top + i * 18);
        }

        if (snapshots.Count < 2)
        {
            var size = g.MeasureString(EmptyText, font);
            g.DrawString(EmptyText, font, Brushes.Gray,
                plot.Left + (plot.Width - size.Width) / 2,
                plot.Top + (plot.Height - size.Height) / 2);
            return;
        }

        // Metric lines
        float xStep = plot.Width / (float)(snapshots.Count - 1);
        foreach (var series in Series)
        {
            var points = new PointF[snapshots.Count];
            for (int i = 0; i < snapshots.Count; i++)
            {
                float v = Math.Clamp(series.Value(snapshots[i]), 0f, MaxValue);
                points[i] = new PointF(plot.Left + i * xStep, plot.Bottom - v / MaxValue * plot.Height);
            }
            using var pen = new Pen(series.Color, 2);
            g.DrawLines(pen, points);
        }

        // X-axis: time span covered
        TimeSpan span = snapshots[^1].Timestamp - snapshots[0].Timestamp;
        g.DrawString($"-{span.TotalSeconds:F0}s", font, Brushes.Gray, plot.Left, plot.Bottom + 4);
        string endLabel = ShowCrashMarker ? "crash" : "now";
        var endSize = g.MeasureString(endLabel, font);
        g.DrawString(endLabel, font, Brushes.Gray, plot.Right - endSize.Width, plot.Bottom + 4);

        if (ShowCrashMarker)
        {
            using var crashPen = new Pen(Color.Red, 2) { DashStyle = DashStyle.Dash };
            g.DrawLine(crashPen, plot.Right, plot.Top, plot.Right, plot.Bottom);
            g.DrawString("CRASH", font, Brushes.Red, plot.Right - 40, plot.Top - 18);
        }
    }
}
