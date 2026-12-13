# WinWarn — hand-off prompt for the hub + agent redesign

Paste everything below the line into a new session and attach the WinWarn project files
(or the zip). It asks for a plan first, not code.

---

I'm evolving a small Windows tray app called **WinWarn** into a fleet-monitoring system.
The current project is attached (C#, .NET 10, WinForms). Please read it first, then help me
**plan** the redesign. Don't start writing implementation code until we've agreed on the plan.

## What exists today

- `WinWarnApp.cs` — tray app (`ApplicationContext`). Samples metrics every 2 s into a 30-sample
  (60 s) rolling buffer, checks thresholds, colours the tray icon, shows balloon alerts.
- `MetricsCollector.cs` — reads CPU usage (performance counter) and CPU temp (WMI
  `MSAcpi_ThermalZoneTemperature`). **GPU usage and GPU temp are placeholders** (random/derived).
- Crash detection — the buffer is written to `%LOCALAPPDATA%\WinWarn\active_session.json`
  every 5 s (atomic write + flush). The file is deleted on clean exit or normal Windows
  shutdown, so if it's still there at next startup, the last 60 s is saved as a crash log.
- `Forms/` — live monitor, crash log viewer (graph with crash marker + notes), settings.
  `MetricGraphPanel` is a shared GDI+ line graph.
- `StartupManager.cs` — "Start with Windows" via the HKCU Run key.
- Models: `MetricSnapshot` (Timestamp, CpuUsage, CpuTemp, GpuUsage, GpuTemp), `CrashLog`, `AppSettings`.

## Where I want to go

1. **Agent on each Windows machine**, running as a Windows Service (starts at boot, no user
   logged in required). It collects metrics and reports them to a central hub. It should
   **find the hub automatically at startup** and report anything new (including crashes it
   detected since last run).
2. **Central hub** that is more stable than the machines reporting to it. It listens for
   agents, stores metrics, and hosts a **web portal**:
   - Graphs of incoming metrics per machine (live and historical)
   - Alerts when problems are detected
   - **Failure events tied to the metrics leading up to them** — e.g. a crash shows the
     window of metrics before it, like the current crash viewer but fleet-wide
   - **Onboarding UI**: new agents show up as pending; I approve or deny them
3. Keep the local tray UI only if it still makes sense (a service runs in session 0 and
   can't show UI, so it'd become an optional companion talking to the local service).

## Things I want the plan to settle

Please recommend an option for each, with brief trade-offs, and flag anything you need me to decide:

- **Hub stack** — I lean toward ASP.NET Core so agent and hub share C# models. Web UI options
  (Blazor vs a JS front end), real-time updates (SignalR vs polling), hosting (Windows box,
  Linux, Docker).
- **Storage** — time-series volume and retention (raw 2 s samples vs downsampled), e.g.
  SQLite to start vs PostgreSQL/TimescaleDB, and how crash windows are stored.
- **Agent ↔ hub protocol** — REST batches vs gRPC vs persistent WebSocket/SignalR; batching
  interval; what happens when the hub is unreachable (local disk queue, replay on reconnect).
- **Discovery** — how an agent finds the hub on a LAN: mDNS/DNS-SD, UDP broadcast, DNS SRV
  record, or a configured URL — and the fallback order. Also how this behaves across subnets.
- **Enrollment and trust** — agent identity (generated ID + key pair?), pending → approved/denied
  flow, what the hub issues on approval (token, client certificate), revocation, and how
  an agent avoids trusting a fake hub that answers discovery. TLS for everything.
- **Crash capture** — the agent can't send while the box is dying, so it must persist the
  rolling window locally (as it does now) and upload on next boot. Also: read the Windows
  Event Log after reboot (Kernel-Power 41, EventLog 6008, BugCheck 1001) to tell a BSOD from
  power loss from a hard reset, and attach that to the event.
- **Better metrics** — real GPU data (e.g. the vendor-neutral "GPU Engine" performance counters
  for usage; NVML/ADLX or LibreHardwareMonitorLib for temperatures — check the current state of
  LibreHardwareMonitor's kernel driver, since the old WinRing0 driver was flagged by Defender),
  plus memory, disk, network, uptime, and an extensible metric model rather than four fixed fields.
- **Alerting** — where rules live (hub-side, so they're consistent), rule types (threshold,
  sustained-for-N-seconds, agent went silent / heartbeat missed), and notification channels.
- **Timestamps** — move to UTC with time-zone display in the UI.
- **Project layout** — e.g. `WinWarn.Shared` (models/contracts), `WinWarn.Agent` (Worker
  Service), `WinWarn.Hub` (web app), `WinWarn.Tray` (optional), tests; plus installer for the
  agent (MSI/MSIX/`sc create`) and how the hub gets deployed.

## What I'd like back

1. A short architecture overview with a diagram.
2. The decisions above with your recommendation for each.
3. A phased plan with small, testable milestones — I'd like the first milestone to be the
   thinnest end-to-end slice: one agent service sending real CPU metrics to a hub that
   stores them and graphs them in a browser.
4. Open questions for me.

Context about me and my setup: _[fill in — e.g. how many machines, same LAN or remote sites,
where the hub would run, whether this is home lab or work, any existing infrastructure like
a domain controller or Docker host]_.
