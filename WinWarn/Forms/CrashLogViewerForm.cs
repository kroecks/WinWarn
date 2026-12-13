using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace WinWarn.Forms;

/// <summary>Lists saved crash logs and graphs the metrics leading up to the selected one.</summary>
public class CrashLogViewerForm : Form
{
    private static readonly Color Background = Color.FromArgb(30, 30, 30);
    private static readonly Color InputBackground = Color.FromArgb(50, 50, 50);

    private readonly string crashLogsFolder;
    private readonly SplitContainer split;
    private readonly ListBox crashListBox;
    private readonly Button deleteButton;
    private readonly MetricGraphPanel graph;
    private readonly TextBox notesTextBox;
    private CrashLog? selectedCrashLog;

    public CrashLogViewerForm(string logsFolder)
    {
        crashLogsFolder = logsFolder;

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        Text = "WinWarn - Crash Logs";
        Size = new Size(900, 600);
        MinimumSize = new Size(500, 420);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Background;

        split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            BackColor = Color.FromArgb(45, 45, 45)
        };
        split.Panel1.BackColor = Background;
        split.Panel2.BackColor = Background;

        // --- Top: list of crashes
        var top = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10)
        };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        top.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        top.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        top.Controls.Add(new Label
        {
            Text = "Crash Logs:",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 5)
        }, 0, 0);

        crashListBox = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false, // otherwise the list snaps to whole rows and leaves gaps
            BackColor = InputBackground,
            ForeColor = Color.White,
            Font = new Font("Consolas", 9),
            Margin = Padding.Empty
        };
        crashListBox.SelectedIndexChanged += CrashListBox_SelectedIndexChanged;
        top.Controls.Add(crashListBox, 0, 1);

        deleteButton = new Button
        {
            Text = "Delete Selected",
            AutoSize = true,
            Enabled = false,
            Margin = new Padding(0, 6, 0, 0)
        };
        deleteButton.Click += DeleteButton_Click;
        top.Controls.Add(deleteButton, 0, 2);

        split.Panel1.Controls.Add(top);

        // --- Bottom: graph + notes
        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10)
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));

        graph = new MetricGraphPanel
        {
            Dock = DockStyle.Fill,
            ShowCrashMarker = true,
            EmptyText = "Select a crash log to see the metrics leading up to it.",
            Margin = Padding.Empty
        };
        bottom.Controls.Add(graph, 0, 0);

        bottom.Controls.Add(new Label
        {
            Text = "Notes:",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 8, 0, 4)
        }, 0, 1);

        notesTextBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = InputBackground,
            ForeColor = Color.White,
            ReadOnly = true,
            Margin = Padding.Empty
        };
        bottom.Controls.Add(notesTextBox, 0, 2);

        split.Panel2.Controls.Add(bottom);
        Controls.Add(split);

        // Splitter sizes can only be set once the container has its real size.
        Load += (s, e) =>
        {
            try
            {
                split.Panel1MinSize = 100;
                split.Panel2MinSize = 180;
                split.SplitterDistance = 170;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Could not set splitter: {ex.Message}");
            }
        };

        ReloadLogs();
    }

    public void ReloadLogs()
    {
        crashListBox.Items.Clear();
        ClearSelection();

        if (Directory.Exists(crashLogsFolder))
        {
            foreach (string file in Directory.GetFiles(crashLogsFolder, "crash_*.json").OrderByDescending(f => f))
            {
                try
                {
                    var log = JsonSerializer.Deserialize<CrashLog>(File.ReadAllText(file));
                    if (log != null)
                        crashListBox.Items.Add(log);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Skipping unreadable crash log {file}: {ex.Message}");
                }
            }
        }

        if (crashListBox.Items.Count == 0)
            crashListBox.Items.Add("No crash logs found");
    }

    private void ClearSelection()
    {
        selectedCrashLog = null;
        deleteButton.Enabled = false;
        notesTextBox.Text = "";
        graph.SetData(null);
    }

    private void CrashListBox_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (crashListBox.SelectedItem is CrashLog log)
        {
            selectedCrashLog = log;
            notesTextBox.Text = log.Notes;
            deleteButton.Enabled = true;
            graph.SetData(log.Snapshots);
        }
        else
        {
            ClearSelection();
        }
    }

    private void DeleteButton_Click(object? sender, EventArgs e)
    {
        if (selectedCrashLog == null)
            return;

        var answer = MessageBox.Show(
            $"Delete the crash log from {selectedCrashLog.CrashTime:g}? This can't be undone.",
            "Delete Crash Log", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (answer != DialogResult.Yes)
            return;

        string file = Path.Combine(crashLogsFolder, $"crash_{selectedCrashLog.Id}.json");
        try
        {
            File.Delete(file);
            ReloadLogs();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error deleting crash log: {ex.Message}", "WinWarn",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
