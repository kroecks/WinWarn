using System;
using System.Diagnostics;
using System.Management;

namespace WinWarn;

/// <summary>
/// Reads the current metrics. Kept separate from the UI so the same code can move
/// into a background agent/service later.
/// </summary>
public sealed class MetricsCollector : IDisposable
{
    private readonly PerformanceCounter? cpuCounter;
    private readonly Random random = new();

    /// <summary>Set when the CPU counter could not be created.</summary>
    public string? InitError { get; }

    public MetricsCollector()
    {
        try
        {
            cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
            cpuCounter.NextValue(); // first read is always 0
        }
        catch (Exception ex)
        {
            InitError = ex.Message;
        }
    }

    public MetricSnapshot Collect()
    {
        float cpuUsage = 0;
        try
        {
            if (cpuCounter != null)
                cpuUsage = cpuCounter.NextValue();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error reading CPU usage: {ex.Message}");
        }

        float gpuUsage = GetGpuUsage();

        return new MetricSnapshot
        {
            Timestamp = DateTime.Now,
            CpuUsage = cpuUsage,
            CpuTemp = GetCpuTemperature(cpuUsage),
            GpuUsage = gpuUsage,
            GpuTemp = GetGpuTemperature(gpuUsage)
        };
    }

    private static float GetCpuTemperature(float cpuUsage)
    {
        // MSAcpi_ThermalZoneTemperature needs admin rights and on many machines reports
        // a motherboard thermal zone rather than the CPU package.
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            using ManagementObjectCollection results = searcher.Get();

            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    double tenthsKelvin = Convert.ToDouble(obj["CurrentTemperature"]);
                    return (float)((tenthsKelvin - 2732) / 10.0);
                }
            }
        }
        catch
        {
            // fall through to the estimate
        }

        // PLACEHOLDER: estimated, not measured.
        return 45 + (cpuUsage / 10);
    }

    // PLACEHOLDER: random value, not a real GPU reading.
    private float GetGpuUsage() => (float)(random.NextDouble() * 60);

    // PLACEHOLDER: derived from the fake GPU usage, not a real reading.
    private static float GetGpuTemperature(float gpuUsage) => 50 + (gpuUsage / 10);

    public void Dispose() => cpuCounter?.Dispose();
}
