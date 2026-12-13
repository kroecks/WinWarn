using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace WinWarn;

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
    public string Id { get; set; } = "";
    public DateTime CrashTime { get; set; }
    public List<MetricSnapshot> Snapshots { get; set; } = new();
    public string Notes { get; set; } = "";

    // Shown in the crash list box.
    public override string ToString() =>
        $"{CrashTime:yyyy-MM-dd HH:mm:ss}    ({Snapshots?.Count ?? 0} samples)";
}

/// <summary>Alert thresholds, saved to settings.json so they survive restarts.</summary>
public class AppSettings
{
    public float CpuUsageThreshold { get; set; } = 80f;
    public float CpuTempThreshold { get; set; } = 75f;
    public float GpuUsageThreshold { get; set; } = 80f;
    public float GpuTempThreshold { get; set; } = 80f;

    public static AppSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Could not read settings, using defaults: {ex.Message}");
        }
        return new AppSettings();
    }

    public void Save(string path)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
