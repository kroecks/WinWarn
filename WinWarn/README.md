# WinWarn

A Windows tray app that samples CPU/GPU usage and temperature every 2 seconds, alerts when
thresholds are crossed, and — if the machine goes down unexpectedly — saves the last 60
seconds of metrics as a crash log you can graph afterwards.

## What you need to install

| To… | Install |
|---|---|
| Build and run from source | **.NET 10 SDK** (Windows x64) — https://dotnet.microsoft.com/download/dotnet/10.0 |
| Edit with an IDE (optional) | **Visual Studio 2026** with the *.NET desktop development* workload, **or** VS Code with the *C# Dev Kit* extension, **or** JetBrains Rider |
| Run a published build on another PC | Nothing if you publish self-contained (below); otherwise the **.NET 10 Desktop Runtime** |

Windows 10 or 11 is required (WinForms, WMI and performance counters are Windows-only).
The two NuGet packages (`System.Management`, `System.Diagnostics.PerformanceCounter`) are
restored automatically on first build.

## Build and run

```powershell
cd WinWarn
dotnet run
```

## Publish a single .exe

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The exe lands in `bin\Release\net10.0-windows\win-x64\publish\WinWarn.exe`. Copy it somewhere
permanent (e.g. `C:\Program Files\WinWarn\` or `%LOCALAPPDATA%\Programs\WinWarn\`) **before**
turning on *Start with Windows*, because the startup entry points at the exe's current path.
(If you move it later, launching it once from the new place updates the entry.)

## Using it

Right-click the tray dot:

- **Show Monitor** — live values and a 60-second graph (window resizes freely)
- **Crash Logs** — past unexpected shutdowns with the metrics leading up to each
- **Settings** — alert thresholds (saved between runs)
- **Start with Windows** — checkmark toggles launch at sign-in (current user, no admin needed)

Tray dot colour: green = normal, orange = over a threshold, red = well over.

## Where data is stored

`%LOCALAPPDATA%\WinWarn\`

- `settings.json` — thresholds
- `active_session.json` — rolling buffer, rewritten every 5 s; deleted on clean exit or normal Windows shutdown
- `CrashLogs\crash_*.json` — one file per detected crash

(Earlier builds used `%LOCALAPPDATA%\SystemMonitor\`. Copy its `CrashLogs` folder across if you want to keep old logs.)

## Known limitations

- **GPU usage and GPU temperature are placeholders** (random/derived values), not real readings.
- **CPU temperature** comes from `MSAcpi_ThermalZoneTemperature`, which needs admin rights and on
  many PCs reports a motherboard zone, not the CPU. Without it, the value is an estimate.
- A crash is "the app didn't exit cleanly", so killing WinWarn from Task Manager also counts as one.

## Changes in 0.2.0

- Renamed to WinWarn; split into separate files with a `.csproj`
- *Start with Windows* toggle in the tray menu
- All windows lay out with docking/table layouts, so they resize without clipping; graphs redraw on resize
- Thresholds persist in `settings.json`
- Normal Windows shutdown/logoff no longer recorded as a crash
- Session file written atomically and flushed to disk, so a crash mid-write can't corrupt it
- A crash is reported once, not again if the app dies before the next save
- Crash list shows readable dates instead of the class name; delete asks for confirmation
- Single-instance guard; tray icon handle leak fixed; graph drawing shared between windows
