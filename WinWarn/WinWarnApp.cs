using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Win32;
using WinWarn.Forms;
using Timer = System.Windows.Forms.Timer;

namespace WinWarn;

/// <summary>Tray application: samples metrics, raises alerts, records the lead-up to crashes.</summary>
public class WinWarnApp : ApplicationContext
{
    private const int SampleIntervalMs = 2000;
    private const int SaveIntervalMs = 5000;
    private const int HistoryCapacity = 30; // 30 samples x 2 s = last 60 seconds

    private readonly NotifyIcon trayIcon;
    private readonly ToolStripMenuItem startupMenuItem;
    private readonly Timer monitorTimer;
    private readonly Timer saveTimer;
    private readonly MetricsCollector collector;

    private readonly Icon greenIcon = CreateColoredIcon(Color.LimeGreen);
    private readonly Icon orangeIcon = CreateColoredIcon(Color.Orange);
    private readonly Icon redIcon = CreateColoredIcon(Color.Red);

    private AppSettings settings;
    private readonly Queue<MetricSnapshot> historyBuffer = new();
    private MetricSnapshot? latest;

    private bool isInAlertState;
    private DateTime lastNotificationTime = DateTime.MinValue;

    private SettingsForm? settingsForm;
    private MonitorForm? monitorForm;
    private CrashLogViewerForm? crashLogViewer;

    // Storage (%LOCALAPPDATA%\WinWarn)
    private readonly string dataFolder;
    private readonly string crashLogsFolder;
    private readonly string activeSessionFile;
    private readonly string settingsFile;

    public WinWarnApp()
    {
        dataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinWarn");
        crashLogsFolder = Path.Combine(dataFolder, "CrashLogs");
        activeSessionFile = Path.Combine(dataFolder, "active_session.json");
        settingsFile = Path.Combine(dataFolder, "settings.json");
        Directory.CreateDirectory(dataFolder);
        Directory.CreateDirectory(crashLogsFolder);

        settings = AppSettings.Load(settingsFile);

        CheckForCrash();

        collector = new MetricsCollector();
        if (collector.InitError != null)
        {
            MessageBox.Show($"Could not start the CPU usage counter: {collector.InitError}",
                "WinWarn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // Tray icon and menu
        startupMenuItem = new ToolStripMenuItem("Start with Windows", null, ToggleStartup);
        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add("Show Monitor", null, ShowMonitor);
        trayMenu.Items.Add("Crash Logs", null, ShowCrashLogs);
        trayMenu.Items.Add("Settings", null, ShowSettings);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add(startupMenuItem);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Exit", null, Exit);
        trayMenu.Opening += (s, e) => startupMenuItem.Checked = SafeIsStartupEnabled();

        trayIcon = new NotifyIcon
        {
            Icon = greenIcon,
            Text = "WinWarn",
            ContextMenuStrip = trayMenu,
            Visible = true
        };
        trayIcon.DoubleClick += ShowMonitor;

        StartupManager.RefreshPathIfEnabled();

        // A normal Windows shutdown/logoff is not a crash.
        SystemEvents.SessionEnded += OnSessionEnded;

        monitorTimer = new Timer { Interval = SampleIntervalMs };
        monitorTimer.Tick += MonitorTimer_Tick;
        monitorTimer.Start();

        saveTimer = new Timer { Interval = SaveIntervalMs };
        saveTimer.Tick += SaveTimer_Tick;
        saveTimer.Start();
    }

    // ---------------------------------------------------------------- crash detection

    /// <summary>
    /// The session file only survives if WinWarn did not exit cleanly (crash, power loss,
    /// forced kill). If it is there on startup, keep it as a crash log.
    /// </summary>
    private void CheckForCrash()
    {
        if (!File.Exists(activeSessionFile))
            return;

        try
        {
            var snapshots = JsonSerializer.Deserialize<List<MetricSnapshot>>(File.ReadAllText(activeSessionFile));
            if (snapshots != null && snapshots.Count > 0)
            {
                DateTime crashTime = snapshots.Last().Timestamp;
                SaveCrashLog(snapshots, crashTime);

                MessageBox.Show(
                    $"Unexpected shutdown detected at {crashTime:g}\n\n" +
                    "The metrics leading up to it have been saved.\n" +
                    "View them from the tray menu: Crash Logs",
                    "WinWarn - Crash Detected",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error checking for crash: {ex.Message}");
        }
        finally
        {
            // Don't report the same crash twice if we go down again before the next save.
            TryDelete(activeSessionFile);
        }
    }

    private void SaveCrashLog(List<MetricSnapshot> snapshots, DateTime crashTime)
    {
        string crashId = crashTime.ToString("yyyy-MM-dd_HH-mm-ss");
        var crashLog = new CrashLog
        {
            Id = crashId,
            CrashTime = crashTime,
            Snapshots = snapshots,
            Notes = ""
        };

        File.WriteAllText(
            Path.Combine(crashLogsFolder, $"crash_{crashId}.json"),
            JsonSerializer.Serialize(crashLog, new JsonSerializerOptions { WriteIndented = true }));
    }

    private void SaveTimer_Tick(object? sender, EventArgs e)
    {
        // Write to a temp file, flush it to disk, then swap it in. A crash mid-write
        // therefore leaves the previous good copy instead of a half-written file.
        string tempFile = activeSessionFile + ".tmp";
        try
        {
            var snapshots = historyBuffer.ToList();
            using (var stream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, snapshots);
                stream.Flush(flushToDisk: true);
            }
            File.Move(tempFile, activeSessionFile, overwrite: true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error saving active session: {ex.Message}");
        }
    }

    private void OnSessionEnded(object? sender, SessionEndedEventArgs e)
    {
        // Windows is logging off or shutting down normally.
        saveTimer.Stop();
        TryDelete(activeSessionFile);
    }

    // ---------------------------------------------------------------- monitoring

    private void MonitorTimer_Tick(object? sender, EventArgs e)
    {
        MetricSnapshot snapshot = collector.Collect();
        latest = snapshot;

        historyBuffer.Enqueue(snapshot);
        while (historyBuffer.Count > HistoryCapacity)
            historyBuffer.Dequeue();

        CheckThresholds(snapshot);
        UpdateTrayIcon(snapshot);

        if (monitorForm != null && !monitorForm.IsDisposed)
            monitorForm.UpdateDisplay(snapshot, historyBuffer.ToList());
    }

    private void CheckThresholds(MetricSnapshot s)
    {
        var lines = new List<string>();
        if (s.CpuUsage > settings.CpuUsageThreshold) lines.Add($"CPU Usage: {s.CpuUsage:F1}%");
        if (s.CpuTemp > settings.CpuTempThreshold) lines.Add($"CPU Temp: {s.CpuTemp:F1}°C");
        if (s.GpuUsage > settings.GpuUsageThreshold) lines.Add($"GPU Usage: {s.GpuUsage:F1}%");
        if (s.GpuTemp > settings.GpuTempThreshold) lines.Add($"GPU Temp: {s.GpuTemp:F1}°C");

        bool alertTriggered = lines.Count > 0;

        if (alertTriggered && !isInAlertState)
        {
            isInAlertState = true;
            ShowNotification("⚠️ Threshold Exceeded", string.Join("\n", lines), ToolTipIcon.Warning);
        }
        else if (!alertTriggered && isInAlertState)
        {
            isInAlertState = false;
            ShowNotification("✓ System Normal", "All metrics returned to normal levels", ToolTipIcon.Info);
        }
    }

    private void UpdateTrayIcon(MetricSnapshot s)
    {
        Icon icon = greenIcon;
        if (isInAlertState)
        {
            bool critical = s.CpuUsage > settings.CpuUsageThreshold + 10 ||
                            s.CpuTemp > settings.CpuTempThreshold + 5 ||
                            s.GpuUsage > settings.GpuUsageThreshold + 10 ||
                            s.GpuTemp > settings.GpuTempThreshold + 5;
            icon = critical ? redIcon : orangeIcon;
        }

        if (!ReferenceEquals(trayIcon.Icon, icon))
            trayIcon.Icon = icon;

        trayIcon.Text = $"WinWarn\n" +
                        $"CPU: {s.CpuUsage:F0}% | {s.CpuTemp:F0}°C\n" +
                        $"GPU: {s.GpuUsage:F0}% | {s.GpuTemp:F0}°C";
    }

    private void ShowNotification(string title, string message, ToolTipIcon icon)
    {
        if ((DateTime.Now - lastNotificationTime).TotalSeconds < 30)
            return;

        lastNotificationTime = DateTime.Now;
        trayIcon.ShowBalloonTip(5000, title, message, icon);
    }

    // ---------------------------------------------------------------- tray icon drawing

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static Icon CreateColoredIcon(Color color)
    {
        using var bmp = new Bitmap(16, 16);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using (var brush = new SolidBrush(color))
                g.FillEllipse(brush, 2, 2, 12, 12);
            using (var pen = new Pen(Color.White, 1.5f))
                g.DrawEllipse(pen, 2, 2, 12, 12);
        }

        // GetHicon creates an unmanaged handle that Icon.FromHandle does not own.
        // Clone into an Icon that owns its own copy, then free the original.
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using Icon temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    // ---------------------------------------------------------------- menu actions

    private static bool SafeIsStartupEnabled()
    {
        try { return StartupManager.IsEnabled(); }
        catch { return false; }
    }

    private void ToggleStartup(object? sender, EventArgs e)
    {
        try
        {
            StartupManager.SetEnabled(!StartupManager.IsEnabled());
            startupMenuItem.Checked = StartupManager.IsEnabled();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not change the startup setting: {ex.Message}",
                "WinWarn", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowMonitor(object? sender, EventArgs e)
    {
        if (monitorForm == null || monitorForm.IsDisposed)
        {
            monitorForm = new MonitorForm();
            monitorForm.UpdateDisplay(latest, historyBuffer.ToList());
        }
        monitorForm.Show();
        monitorForm.WindowState = monitorForm.WindowState == FormWindowState.Minimized
            ? FormWindowState.Normal
            : monitorForm.WindowState;
        monitorForm.BringToFront();
        monitorForm.Activate();
    }

    private void ShowCrashLogs(object? sender, EventArgs e)
    {
        if (crashLogViewer == null || crashLogViewer.IsDisposed)
            crashLogViewer = new CrashLogViewerForm(crashLogsFolder);
        else
            crashLogViewer.ReloadLogs();

        crashLogViewer.Show();
        crashLogViewer.BringToFront();
        crashLogViewer.Activate();
    }

    private void ShowSettings(object? sender, EventArgs e)
    {
        if (settingsForm == null || settingsForm.IsDisposed)
        {
            settingsForm = new SettingsForm(settings);
            settingsForm.SettingsSaved += (s, newSettings) =>
            {
                settings = newSettings;
                try
                {
                    settings.Save(settingsFile);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Thresholds applied, but could not be saved: {ex.Message}",
                        "WinWarn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
        }
        settingsForm.Show();
        settingsForm.BringToFront();
        settingsForm.Activate();
    }

    private void Exit(object? sender, EventArgs e)
    {
        monitorTimer.Stop();
        saveTimer.Stop();

        // Clean exit: removing the session file is what marks this as "not a crash".
        TryDelete(activeSessionFile);

        SystemEvents.SessionEnded -= OnSessionEnded;
        collector.Dispose();

        trayIcon.Visible = false;
        trayIcon.Dispose();
        greenIcon.Dispose();
        orangeIcon.Dispose();
        redIcon.Dispose();

        ExitThread();
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not delete {path}: {ex.Message}");
        }
    }
}
