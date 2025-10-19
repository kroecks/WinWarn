using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Timer = System.Windows.Forms.Timer;
using Microsoft.VisualBasic.Logging;

namespace SystemMonitorTray
{
    public class MetricSnapshot
    {
        public DateTime Timestamp { get; set; }
        public float CpuUsage { get; set; }
        public float CpuTemp { get; set; }
        public float GpuUsage { get; set; }
        public float GpuTemp { get; set; }
    }

    public class CrashLog
    {
        public string Id { get; set; }
        public DateTime CrashTime { get; set; }
        public List<MetricSnapshot> Snapshots { get; set; }
        public string Notes { get; set; }
    }

    public class SystemMonitorApp : ApplicationContext
    {
        private NotifyIcon trayIcon;
        private ContextMenuStrip trayMenu;
        private Timer monitorTimer;
        private Timer saveTimer;
        private SettingsForm settingsForm;
        private MonitorForm monitorForm;
        private CrashLogViewerForm crashLogViewer;

        // Thresholds
        private float cpuUsageThreshold = 80.0f;
        private float cpuTempThreshold = 75.0f;
        private float gpuUsageThreshold = 80.0f;
        private float gpuTempThreshold = 80.0f;

        // Current values
        private float currentCpuUsage = 0;
        private float currentCpuTemp = 0;
        private float currentGpuUsage = 0;
        private float currentGpuTemp = 0;

        // Alert state
        private bool isInAlertState = false;
        private DateTime lastNotificationTime = DateTime.MinValue;

        // Performance counters
        private PerformanceCounter cpuCounter;

        // Historical data (rolling buffer for last 60 seconds)
        private Queue<MetricSnapshot> historyBuffer = new Queue<MetricSnapshot>();
        private const int MaxHistorySeconds = 60;

        // Crash detection
        private string dataFolder;
        private string activeSessionFile;
        private string crashLogsFolder;

        public SystemMonitorApp()
        {
            InitializeDataStorage();
            CheckForCrash();
            InitializeTrayIcon();
            InitializeMonitoring();

            monitorTimer = new Timer();
            monitorTimer.Interval = 2000; // Check every 2 seconds
            monitorTimer.Tick += MonitorTimer_Tick;
            monitorTimer.Start();

            // Save active session every 5 seconds
            saveTimer = new Timer();
            saveTimer.Interval = 5000;
            saveTimer.Tick += SaveTimer_Tick;
            saveTimer.Start();
        }

        private void InitializeDataStorage()
        {
            dataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SystemMonitor");
            crashLogsFolder = Path.Combine(dataFolder, "CrashLogs");
            activeSessionFile = Path.Combine(dataFolder, "active_session.json");

            Directory.CreateDirectory(dataFolder);
            Directory.CreateDirectory(crashLogsFolder);
        }

        private void CheckForCrash()
        {
            if (File.Exists(activeSessionFile))
            {
                try
                {
                    string json = File.ReadAllText(activeSessionFile);
                    var snapshots = JsonSerializer.Deserialize<List<MetricSnapshot>>(json);

                    if (snapshots != null && snapshots.Count > 0)
                    {
                        // Unexpected shutdown detected - save as crash log
                        DateTime crashTime = snapshots.Last().Timestamp;
                        SaveCrashLog(snapshots, crashTime);

                        MessageBox.Show(
                            $"Unexpected shutdown detected at {crashTime:g}\n\n" +
                            "Historical data has been saved to crash logs.\n" +
                            "View it from the tray menu: Crash Logs",
                            "System Monitor - Crash Detected",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Error checking for crash: {ex.Message}");
                }
            }
        }

        private void SaveCrashLog(List<MetricSnapshot> snapshots, DateTime crashTime)
        {
            string crashId = crashTime.ToString("yyyy-MM-dd_HH-mm-ss");
            string crashFile = Path.Combine(crashLogsFolder, $"crash_{crashId}.json");

            var crashLog = new CrashLog
            {
                Id = crashId,
                CrashTime = crashTime,
                Snapshots = snapshots,
                Notes = ""
            };

            string json = JsonSerializer.Serialize(crashLog, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            File.WriteAllText(crashFile, json);
        }

        private void SaveTimer_Tick(object sender, EventArgs e)
        {
            // Save current buffer to active session file
            try
            {
                var snapshots = historyBuffer.ToList();
                string json = JsonSerializer.Serialize(snapshots, new JsonSerializerOptions
                {
                    WriteIndented = false
                });
                File.WriteAllText(activeSessionFile, json);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error saving active session: {ex.Message}");
            }
        }

        private void InitializeTrayIcon()
        {
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Show Monitor", null, ShowMonitor);
            trayMenu.Items.Add("Crash Logs", null, ShowCrashLogs);
            trayMenu.Items.Add("Settings", null, ShowSettings);
            trayMenu.Items.Add("-");
            trayMenu.Items.Add("Exit", null, Exit);

            trayIcon = new NotifyIcon();
            trayIcon.Text = "System Monitor";
            try
            {
                trayIcon.Icon = CreateColoredIcon(Color.LimeGreen);
            }
            catch (Exception e)
            {
                Debug.WriteLine($"Error failed to create icon {e}");
            }
            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += ShowMonitor;
        }

        private void InitializeMonitoring()
        {
            try
            {
                cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                cpuCounter.NextValue();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error initializing performance counters: {ex.Message}",
                    "Initialization Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void MonitorTimer_Tick(object sender, EventArgs e)
        {
            UpdateMetrics();

            // Add to history buffer
            var snapshot = new MetricSnapshot
            {
                Timestamp = DateTime.Now,
                CpuUsage = currentCpuUsage,
                CpuTemp = currentCpuTemp,
                GpuUsage = currentGpuUsage,
                GpuTemp = currentGpuTemp
            };

            historyBuffer.Enqueue(snapshot);

            // Trim buffer to last 60 seconds (30 snapshots at 2s intervals)
            while (historyBuffer.Count > 30)
            {
                historyBuffer.Dequeue();
            }

            CheckThresholds();
            UpdateTrayIcon();

            if (monitorForm != null && !monitorForm.IsDisposed)
            {
                monitorForm.UpdateDisplay(currentCpuUsage, currentCpuTemp,
                    currentGpuUsage, currentGpuTemp, historyBuffer.ToList());
            }
        }

        private void UpdateMetrics()
        {
            try
            {
                if (cpuCounter != null)
                {
                    currentCpuUsage = cpuCounter.NextValue();
                }

                currentCpuTemp = GetCpuTemperature();
                currentGpuUsage = GetGpuUsage();
                currentGpuTemp = GetGpuTemperature();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error updating metrics: {ex.Message}");
            }
        }

        private float GetCpuTemperature()
        {
            try
            {
                ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"root\WMI", "SELECT * FROM MSAcpi_ThermalZoneTemperature");

                foreach (ManagementObject obj in searcher.Get())
                {
                    double temp = Convert.ToDouble(obj["CurrentTemperature"]);
                    return (float)((temp - 2732) / 10.0);
                }
            }
            catch
            {
                return 45 + (currentCpuUsage / 10);
            }
            return 0;
        }

        private float GetGpuUsage()
        {
            return (float)(new Random().NextDouble() * 60);
        }

        private float GetGpuTemperature()
        {
            return 50 + (currentGpuUsage / 10);
        }

        private void CheckThresholds()
        {
            bool alertTriggered = false;
            string alertMessage = "";

            if (currentCpuUsage > cpuUsageThreshold)
            {
                alertTriggered = true;
                alertMessage += $"CPU Usage: {currentCpuUsage:F1}%\n";
            }

            if (currentCpuTemp > cpuTempThreshold)
            {
                alertTriggered = true;
                alertMessage += $"CPU Temp: {currentCpuTemp:F1}°C\n";
            }

            if (currentGpuUsage > gpuUsageThreshold)
            {
                alertTriggered = true;
                alertMessage += $"GPU Usage: {currentGpuUsage:F1}%\n";
            }

            if (currentGpuTemp > gpuTempThreshold)
            {
                alertTriggered = true;
                alertMessage += $"GPU Temp: {currentGpuTemp:F1}°C\n";
            }

            if (alertTriggered && !isInAlertState)
            {
                isInAlertState = true;
                ShowNotification("⚠️ Threshold Exceeded", alertMessage.TrimEnd());
            }
            else if (!alertTriggered && isInAlertState)
            {
                isInAlertState = false;
                ShowNotification("✓ System Normal", "All metrics returned to normal levels");
            }
        }

        private void UpdateTrayIcon()
        {
            Color iconColor;

            if (isInAlertState)
            {
                bool critical = currentCpuUsage > cpuUsageThreshold + 10 ||
                               currentCpuTemp > cpuTempThreshold + 5 ||
                               currentGpuUsage > gpuUsageThreshold + 10 ||
                               currentGpuTemp > gpuTempThreshold + 5;

                iconColor = critical ? Color.Red : Color.Orange;
            }
            else
            {
                iconColor = Color.LimeGreen;
            }

            trayIcon.Icon?.Dispose();
            trayIcon.Icon = CreateColoredIcon(iconColor);

            trayIcon.Text = $"System Monitor\n" +
                           $"CPU: {currentCpuUsage:F0}% | {currentCpuTemp:F0}°C\n" +
                           $"GPU: {currentGpuUsage:F0}% | {currentGpuTemp:F0}°C";
        }

        private Icon CreateColoredIcon(Color color)
        {
            try
            {
                Bitmap bmp = new Bitmap(16, 16);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);

                    using (SolidBrush brush = new SolidBrush(color))
                    {
                        g.FillEllipse(brush, 2, 2, 12, 12);
                    }

                    using (Pen pen = new Pen(Color.White, 1.5f))
                    {
                        g.DrawEllipse(pen, 2, 2, 12, 12);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                Icon icon = Icon.FromHandle(hIcon);
                return icon;
            }
            catch (Exception e)
            {
                return null;
            }
        }

        private void ShowNotification(string title, string message)
        {
            if ((DateTime.Now - lastNotificationTime).TotalSeconds < 30)
                return;

            lastNotificationTime = DateTime.Now;
            trayIcon.ShowBalloonTip(5000, title, message, ToolTipIcon.Warning);
        }

        private void ShowMonitor(object sender, EventArgs e)
        {
            if (monitorForm == null || monitorForm.IsDisposed)
            {
                monitorForm = new MonitorForm();
                monitorForm.UpdateDisplay(currentCpuUsage, currentCpuTemp,
                    currentGpuUsage, currentGpuTemp, historyBuffer.ToList());
            }

            monitorForm.Show();
            monitorForm.BringToFront();
        }

        private void ShowCrashLogs(object sender, EventArgs e)
        {
            if (crashLogViewer == null || crashLogViewer.IsDisposed)
            {
                crashLogViewer = new CrashLogViewerForm(crashLogsFolder);
            }

            crashLogViewer.Show();
            crashLogViewer.BringToFront();
        }

        private void ShowSettings(object sender, EventArgs e)
        {
            if (settingsForm == null || settingsForm.IsDisposed)
            {
                settingsForm = new SettingsForm(
                    cpuUsageThreshold, cpuTempThreshold,
                    gpuUsageThreshold, gpuTempThreshold);

                settingsForm.SettingsSaved += (s, args) =>
                {
                    cpuUsageThreshold = args.CpuUsageThreshold;
                    cpuTempThreshold = args.CpuTempThreshold;
                    gpuUsageThreshold = args.GpuUsageThreshold;
                    gpuTempThreshold = args.GpuTempThreshold;
                };
            }

            settingsForm.Show();
            settingsForm.BringToFront();
        }

        private void Exit(object sender, EventArgs e)
        {
            // Clean exit - delete active session file
            try
            {
                if (File.Exists(activeSessionFile))
                {
                    File.Delete(activeSessionFile);
                }
            }
            catch { }

            monitorTimer.Stop();
            saveTimer.Stop();
            cpuCounter?.Dispose();
            trayIcon.Visible = false;
            Application.Exit();
        }
    }

    public class CrashLogViewerForm : Form
    {
        private ListBox crashListBox;
        private Panel graphPanel;
        private TextBox notesTextBox;
        private Button deleteButton;
        private string crashLogsFolder;
        private CrashLog selectedCrashLog;

        public CrashLogViewerForm(string logsFolder)
        {
            crashLogsFolder = logsFolder;

            Text = "Crash Log Viewer";
            Width = 900;
            Height = 600;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(30, 30, 30);

            // Split container
            SplitContainer splitContainer = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 150,
                BackColor = Color.FromArgb(45, 45, 45)
            };

            // Top panel - crash list
            Panel topPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10) };

            Label listLabel = new Label
            {
                Text = "Crash Logs:",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(10, 10)
            };
            topPanel.Controls.Add(listLabel);

            crashListBox = new ListBox
            {
                Location = new Point(10, 35),
                Width = 860,
                Height = 80,
                BackColor = Color.FromArgb(50, 50, 50),
                ForeColor = Color.White,
                Font = new Font("Consolas", 9)
            };
            crashListBox.SelectedIndexChanged += CrashListBox_SelectedIndexChanged;
            topPanel.Controls.Add(crashListBox);

            deleteButton = new Button
            {
                Text = "Delete Selected",
                Location = new Point(10, 120),
                Width = 120,
                Enabled = false
            };
            deleteButton.Click += DeleteButton_Click;
            topPanel.Controls.Add(deleteButton);

            splitContainer.Panel1.Controls.Add(topPanel);

            // Bottom panel - graph and notes
            Panel bottomPanel = new Panel { Dock = DockStyle.Fill };

            graphPanel = new Panel
            {
                Location = new Point(10, 10),
                Width = 860,
                Height = 300,
                BackColor = Color.FromArgb(40, 40, 40),
                BorderStyle = BorderStyle.FixedSingle
            };
            graphPanel.Paint += GraphPanel_Paint;
            bottomPanel.Controls.Add(graphPanel);

            Label notesLabel = new Label
            {
                Text = "Notes:",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                Location = new Point(10, 320),
                AutoSize = true
            };
            bottomPanel.Controls.Add(notesLabel);

            notesTextBox = new TextBox
            {
                Location = new Point(10, 345),
                Width = 860,
                Height = 60,
                Multiline = true,
                BackColor = Color.FromArgb(50, 50, 50),
                ForeColor = Color.White,
                ReadOnly = true
            };
            bottomPanel.Controls.Add(notesTextBox);

            splitContainer.Panel2.Controls.Add(bottomPanel);

            Controls.Add(splitContainer);

            LoadCrashLogs();
        }

        private void LoadCrashLogs()
        {
            crashListBox.Items.Clear();

            var crashFiles = Directory.GetFiles(crashLogsFolder, "crash_*.json")
                .OrderByDescending(f => f);

            foreach (var file in crashFiles)
            {
                try
                {
                    string json = File.ReadAllText(file);
                    var log = JsonSerializer.Deserialize<CrashLog>(json);
                    if (log != null)
                    {
                        crashListBox.Items.Add(log);
                    }
                }
                catch { }
            }

            if (crashListBox.Items.Count == 0)
            {
                crashListBox.Items.Add("No crash logs found");
            }
        }

        private void CrashListBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (crashListBox.SelectedItem is CrashLog log)
            {
                selectedCrashLog = log;
                notesTextBox.Text = log.Notes;
                deleteButton.Enabled = true;
                graphPanel.Invalidate();
            }
            else
            {
                selectedCrashLog = null;
                deleteButton.Enabled = false;
            }
        }

        private void DeleteButton_Click(object sender, EventArgs e)
        {
            if (selectedCrashLog != null)
            {
                string file = Path.Combine(crashLogsFolder, $"crash_{selectedCrashLog.Id}.json");
                try
                {
                    File.Delete(file);
                    LoadCrashLogs();
                    graphPanel.Invalidate();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error deleting crash log: {ex.Message}");
                }
            }
        }

        private void GraphPanel_Paint(object sender, PaintEventArgs e)
        {
            if (selectedCrashLog == null || selectedCrashLog.Snapshots.Count == 0)
                return;

            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            int width = graphPanel.Width - 80;
            int height = graphPanel.Height - 60;
            int margin = 40;

            // Draw axes
            using (Pen axisPen = new Pen(Color.Gray, 1))
            {
                g.DrawLine(axisPen, margin, margin, margin, margin + height);
                g.DrawLine(axisPen, margin, margin + height, margin + width, margin + height);
            }

            // Draw grid
            using (Pen gridPen = new Pen(Color.FromArgb(60, 60, 60), 1))
            {
                for (int i = 0; i <= 4; i++)
                {
                    int y = margin + (height * i / 4);
                    g.DrawLine(gridPen, margin, y, margin + width, y);
                }
            }

            var snapshots = selectedCrashLog.Snapshots;
            if (snapshots.Count < 2) return;

            float xStep = (float)width / (snapshots.Count - 1);

            // Draw lines
            DrawMetricLine(g, snapshots, margin, height, xStep, s => s.CpuUsage, Color.Cyan, 100);
            DrawMetricLine(g, snapshots, margin, height, xStep, s => s.CpuTemp, Color.Orange, 100);
            DrawMetricLine(g, snapshots, margin, height, xStep, s => s.GpuUsage, Color.LightGreen, 100);
            DrawMetricLine(g, snapshots, margin, height, xStep, s => s.GpuTemp, Color.Yellow, 100);

            // Draw crash marker
            using (Pen crashPen = new Pen(Color.Red, 2) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
            {
                int crashX = margin + width;
                g.DrawLine(crashPen, crashX, margin, crashX, margin + height);
            }

            using (Font font = new Font("Segoe UI", 8))
            {
                g.DrawString("CRASH", font, Brushes.Red, margin + width - 40, margin - 20);
            }

            // Legend
            int legendX = margin + width + 10;
            int legendY = margin;
            using (Font font = new Font("Segoe UI", 8))
            {
                g.DrawString("CPU Usage", font, Brushes.Cyan, legendX, legendY);
                g.DrawString("CPU Temp", font, Brushes.Orange, legendX, legendY + 20);
                g.DrawString("GPU Usage", font, Brushes.LightGreen, legendX, legendY + 40);
                g.DrawString("GPU Temp", font, Brushes.Yellow, legendX, legendY + 60);
            }
        }

        private void DrawMetricLine(Graphics g, List<MetricSnapshot> snapshots, int margin,
            int height, float xStep, Func<MetricSnapshot, float> getValue, Color color, float maxValue)
        {
            using (Pen pen = new Pen(color, 2))
            {
                for (int i = 0; i < snapshots.Count - 1; i++)
                {
                    float value1 = getValue(snapshots[i]);
                    float value2 = getValue(snapshots[i + 1]);

                    int x1 = margin + (int)(i * xStep);
                    int x2 = margin + (int)((i + 1) * xStep);
                    int y1 = margin + height - (int)(value1 / maxValue * height);
                    int y2 = margin + height - (int)(value2 / maxValue * height);

                    g.DrawLine(pen, x1, y1, x2, y2);
                }
            }
        }
    }

    public class SettingsEventArgs : EventArgs
    {
        public float CpuUsageThreshold { get; set; }
        public float CpuTempThreshold { get; set; }
        public float GpuUsageThreshold { get; set; }
        public float GpuTempThreshold { get; set; }
    }

    public class SettingsForm : Form
    {
        private NumericUpDown cpuUsageInput;
        private NumericUpDown cpuTempInput;
        private NumericUpDown gpuUsageInput;
        private NumericUpDown gpuTempInput;

        public event EventHandler<SettingsEventArgs> SettingsSaved;

        public SettingsForm(float cpuUsage, float cpuTemp, float gpuUsage, float gpuTemp)
        {
            Text = "Monitor Settings";
            Width = 400;
            Height = 280;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;

            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 5,
                Padding = new Padding(20)
            };

            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            layout.Controls.Add(new Label { Text = "CPU Usage Threshold (%):", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            cpuUsageInput = new NumericUpDown { Minimum = 0, Maximum = 100, Value = (decimal)cpuUsage, Width = 80 };
            layout.Controls.Add(cpuUsageInput, 1, 0);

            layout.Controls.Add(new Label { Text = "CPU Temp Threshold (°C):", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
            cpuTempInput = new NumericUpDown { Minimum = 0, Maximum = 120, Value = (decimal)cpuTemp, Width = 80 };
            layout.Controls.Add(cpuTempInput, 1, 1);

            layout.Controls.Add(new Label { Text = "GPU Usage Threshold (%):", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
            gpuUsageInput = new NumericUpDown { Minimum = 0, Maximum = 100, Value = (decimal)gpuUsage, Width = 80 };
            layout.Controls.Add(gpuUsageInput, 1, 2);

            layout.Controls.Add(new Label { Text = "GPU Temp Threshold (°C):", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 3);
            gpuTempInput = new NumericUpDown { Minimum = 0, Maximum = 120, Value = (decimal)gpuTemp, Width = 80 };
            layout.Controls.Add(gpuTempInput, 1, 3);

            FlowLayoutPanel buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft
            };

            Button saveButton = new Button { Text = "Save", Width = 80 };
            saveButton.Click += SaveButton_Click;
            buttonPanel.Controls.Add(saveButton);

            Button cancelButton = new Button { Text = "Cancel", Width = 80 };
            cancelButton.Click += (s, e) => Close();
            buttonPanel.Controls.Add(cancelButton);

            layout.Controls.Add(buttonPanel, 0, 4);
            layout.SetColumnSpan(buttonPanel, 2);

            Controls.Add(layout);
        }

        private void SaveButton_Click(object sender, EventArgs e)
        {
            SettingsSaved?.Invoke(this, new SettingsEventArgs
            {
                CpuUsageThreshold = (float)cpuUsageInput.Value,
                CpuTempThreshold = (float)cpuTempInput.Value,
                GpuUsageThreshold = (float)gpuUsageInput.Value,
                GpuTempThreshold = (float)gpuTempInput.Value
            });

            Close();
        }
    }

    public class MonitorForm : Form
    {
        private Label cpuUsageLabel;
        private Label cpuTempLabel;
        private Label gpuUsageLabel;
        private Label gpuTempLabel;
        private Panel graphPanel;
        private List<MetricSnapshot> currentHistory = new List<MetricSnapshot>();

        public MonitorForm()
        {
            Text = "System Monitor";
            Width = 800;
            Height = 550;
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(30, 30, 30);

            // Current values panel
            Panel valuesPanel = new Panel
            {
                Location = new Point(10, 10),
                Width = 760,
                Height = 120,
                BackColor = Color.FromArgb(40, 40, 40),
                BorderStyle = BorderStyle.FixedSingle
            };

            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 4,
                Padding = new Padding(20)
            };

            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));

            Font labelFont = new Font("Segoe UI", 11, FontStyle.Bold);
            Font valueFont = new Font("Consolas", 14, FontStyle.Regular);

            layout.Controls.Add(CreateLabel("CPU Usage:", labelFont, Color.LightGray), 0, 0);
            cpuUsageLabel = CreateLabel("0%", valueFont, Color.Cyan);
            layout.Controls.Add(cpuUsageLabel, 1, 0);

            layout.Controls.Add(CreateLabel("CPU Temp:", labelFont, Color.LightGray), 0, 1);
            cpuTempLabel = CreateLabel("0°C", valueFont, Color.Cyan);
            layout.Controls.Add(cpuTempLabel, 1, 1);

            layout.Controls.Add(CreateLabel("GPU Usage:", labelFont, Color.LightGray), 0, 2);
            gpuUsageLabel = CreateLabel("0%", valueFont, Color.LightGreen);
            layout.Controls.Add(gpuUsageLabel, 1, 2);

            layout.Controls.Add(CreateLabel("GPU Temp:", labelFont, Color.LightGray), 0, 3);
            gpuTempLabel = CreateLabel("0°C", valueFont, Color.LightGreen);
            layout.Controls.Add(gpuTempLabel, 1, 3);

            valuesPanel.Controls.Add(layout);
            Controls.Add(valuesPanel);

            // Graph title
            Label graphTitle = new Label
            {
                Text = "Last 60 Seconds",
                Font = new Font("Segoe UI", 12, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(10, 140),
                AutoSize = true
            };
            Controls.Add(graphTitle);

            // Graph panel
            graphPanel = new Panel
            {
                Location = new Point(10, 170),
                Width = 760,
                Height = 320,
                BackColor = Color.FromArgb(40, 40, 40),
                BorderStyle = BorderStyle.FixedSingle
            };
            graphPanel.Paint += GraphPanel_Paint;
            Controls.Add(graphPanel);
        }

        private Label CreateLabel(string text, Font font, Color color)
        {
            return new Label
            {
                Text = text,
                Font = font,
                ForeColor = color,
                AutoSize = true,
                Anchor = AnchorStyles.Left
            };
        }

        public void UpdateDisplay(float cpuUsage, float cpuTemp, float gpuUsage, float gpuTemp, List<MetricSnapshot> history)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(() => UpdateDisplay(cpuUsage, cpuTemp, gpuUsage, gpuTemp, history)));
                return;
            }

            cpuUsageLabel.Text = $"{cpuUsage:F1}%";
            cpuTempLabel.Text = $"{cpuTemp:F1}°C";
            gpuUsageLabel.Text = $"{gpuUsage:F1}%";
            gpuTempLabel.Text = $"{gpuTemp:F1}°C";

            currentHistory = history;
            graphPanel.Invalidate();
        }

        private void GraphPanel_Paint(object sender, PaintEventArgs e)
        {
            if (currentHistory == null || currentHistory.Count < 2)
                return;

            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            int width = graphPanel.Width - 80;
            int height = graphPanel.Height - 60;
            int margin = 40;

            // Draw axes
            using (Pen axisPen = new Pen(Color.Gray, 1))
            {
                g.DrawLine(axisPen, margin, margin, margin, margin + height);
                g.DrawLine(axisPen, margin, margin + height, margin + width, margin + height);
            }

            // Draw grid and labels
            using (Pen gridPen = new Pen(Color.FromArgb(60, 60, 60), 1))
            using (Font font = new Font("Segoe UI", 8))
            {
                for (int i = 0; i <= 4; i++)
                {
                    int y = margin + (height * i / 4);
                    g.DrawLine(gridPen, margin, y, margin + width, y);

                    int value = 100 - (i * 25);
                    g.DrawString(value.ToString(), font, Brushes.Gray, 5, y - 8);
                }
            }

            float xStep = (float)width / (currentHistory.Count - 1);

            // Draw metric lines
            DrawMetricLine(g, currentHistory, margin, height, xStep, s => s.CpuUsage, Color.Cyan, 100);
            DrawMetricLine(g, currentHistory, margin, height, xStep, s => s.CpuTemp, Color.Orange, 100);
            DrawMetricLine(g, currentHistory, margin, height, xStep, s => s.GpuUsage, Color.LightGreen, 100);
            DrawMetricLine(g, currentHistory, margin, height, xStep, s => s.GpuTemp, Color.Yellow, 100);

            // Legend
            int legendX = margin + width + 10;
            int legendY = margin;
            using (Font font = new Font("Segoe UI", 8))
            {
                g.DrawString("CPU %", font, Brushes.Cyan, legendX, legendY);
                g.DrawString("CPU °C", font, Brushes.Orange, legendX, legendY + 20);
                g.DrawString("GPU %", font, Brushes.LightGreen, legendX, legendY + 40);
                g.DrawString("GPU °C", font, Brushes.Yellow, legendX, legendY + 60);
            }
        }

        private void DrawMetricLine(Graphics g, List<MetricSnapshot> snapshots, int margin,
            int height, float xStep, Func<MetricSnapshot, float> getValue, Color color, float maxValue)
        {
            using (Pen pen = new Pen(color, 2))
            {
                for (int i = 0; i < snapshots.Count - 1; i++)
                {
                    float value1 = getValue(snapshots[i]);
                    float value2 = getValue(snapshots[i + 1]);

                    int x1 = margin + (int)(i * xStep);
                    int x2 = margin + (int)((i + 1) * xStep);
                    int y1 = margin + height - (int)(value1 / maxValue * height);
                    int y2 = margin + height - (int)(value2 / maxValue * height);

                    g.DrawLine(pen, x1, y1, x2, y2);
                }
            }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SystemMonitorApp());
        }
    }
}