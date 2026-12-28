<div align="center">

# PWE PC MONITOR

[简体中文](README.zh-CN.md)

**A calm Windows hardware monitor from PWE.**

Current release version: **0.9.0**

</div>

PWE PC MONITOR is the Windows companion to [PWE Monitor](https://github.com/kenshinice-ai/pwemacmonitor), the Mac app. It keeps the wing mark, navy/amber palette, typography, calm/warm/hot status language, compact dashboard and 1–5 second sampling rhythm while using Windows-native telemetry and LibreHardwareMonitor.

## Current features

- Windows notification-area icon with CPU activity rule and health colour.
- Left-click dashboard; right-click settings and quit menu. The tray dashboard dismisses itself when focus moves to the desktop or another window.
- Optional always-on-top floating widget that dynamically adds readable CPU, GPU, memory, power, battery and fan metrics while hiding unsupported fields.
- CPU usage, frequency, temperature, package power and per-core bars when available.
- GPU usage, frequency, temperature and power when available.
- Vendor-aware GPU temperature sources: NVIDIA NVAPI, AMD ADL and Intel IGCL through the installed graphics driver, with the selected provider retained in sensor diagnostics.
- Memory, system drive capacity, network throughput/address, battery and top processes.
- Explicit **Optimize memory** action trims eligible large same-session process working sets without terminating processes. Current and previous foreground applications are excluded, process creation time is rechecked, and the result reports an estimated working-set delta rather than guaranteed free RAM.
- Read-only fan RPM display. **There is no fan-control or hardware-write path.**
- 89-sample CPU, GPU and power history.
- System, dark and light themes using the PWE brand palette.
- English and Simplified Chinese. The app follows the Windows language; **Language · 语言** in either menu changes it.
- 1, 2, 3 or 5 second refresh intervals.
- Optional full sensor list.
- Launch-at-login setting stored for the current Windows user.
- Graceful fallback to basic Windows metrics if enhanced hardware sensors are unavailable.
- Unsupported or protected motherboard temperature and fan channels are recorded in Sensor diagnostics instead of being treated as zero.
- CPU/GPU temperature diagnostics distinguish missing PawnIO, missing elevation and channels that the hardware/driver does not expose.
- GPU temperature selection prefers the vendor's core/edge channel instead of accidentally showing a memory-junction or hotspot value as the main GPU temperature. Hotspot and memory channels remain available in the full sensor list.
- Explicit **Get PawnIO** and **Recheck sensors** actions are available from the dashboard, Settings menu and tray menu.
- PawnIO is optional: without it, the app stays in native sensor mode and does not probe protected motherboard controller registers.
- Empty or unsupported values are hidden from the dashboard and floating widget. Their sensor diagnostics remain available from Settings and the tray menu.
- System-drive capacity is labelled by volume. Physical-disk temperature and throughput are retained in **All Sensors**, not combined with the system volume without a verified device mapping.
- CPU/network counters warm up before displaying rates. Missing samples create history gaps instead of false zero readings; network switching resets the adapter baseline.

In the focused floating widget, **F2** opens details, **Escape** closes details, and **Ctrl+Shift+M** asks whether to optimize memory. These are window-level, not global shortcuts. Details retain keyboard focus and memory-operation completion feedback stays available for at least four seconds unless explicitly dismissed. Disabling the widget closes its details and background memory actions cannot reopen it.

Version 0.9.0 adds an installer and corrects what some PCs showed. A processor whose name mentions its graphics (many AMD Ryzen laptops) was also counted as a GPU, so the GPU temperature could show the processor's. Without administrator access the CPU no longer reads 0 W, and the THERMALS card says what is missing. Windows readings appear at once while the sensors open. The dashboard has even processor rows, a slim scroll bar and menus that follow the dark theme, and the floating widget returns to where you left it.

Version 0.8.2 changes two pieces of wording and nothing else: the **Optimize memory** confirmation now leads with the warning, and the dashboard footer carries the current house signature, PWE · 天域出品. Sampling, telemetry and memory behaviour are as in 0.8.1.

Version 0.8.1 refined the existing PWE interface using the apple-design principles of immediate feedback, reversible disclosure and readable materials: the compact bar fits the available metrics, hover details fade in and out from their current opacity, buttons expose pressed/keyboard-focus states, and memory results wrap instead of being squeezed beside the action. Windows theme changes apply live in System mode; transparency-off uses opaque surfaces, high contrast uses system colours, and animation-off settles immediately. No new monitoring features or production dependencies are introduced.

## Interface preview

The always-on widget stays compact for a quick glance: vector glyphs carry the CPU, memory and GPU/power/battery values without repeating labels. Rest the pointer on it to open a calm detail panel where each readable channel, including SSD capacity, returns with its icon and full text label. The panel reflows around readable channels, while unsupported fields stay out of the way and remain available in Settings diagnostics.

![PWE PC MONITOR compact bar and hover detail preview](docs/readme-floating-widget.svg)

<sub>Static vector overview; values are illustrative, not captured live readings. Current Windows CI also exports actual WPF compact/detail renders using synthetic data, including light/dark and sparse-metric layouts.</sub>

## Requirements

- Windows 10 version 2004 or later, or Windows 11.
- x64 PC for the first packaged build.
- Some motherboard, CPU-temperature and fan sensors require LibreHardwareMonitor's PawnIO hardware-access layer and may not be exposed by every PC or laptop.

Missing or unsupported measurements are hidden from the dashboard and floating widget; the app does not invent or estimate unavailable sensor values. Open **Settings → Sensor diagnostics** to see the channels that the current hardware or driver did not expose.

## Download a public Windows build

Use the repository's [Releases](https://github.com/kenshinice-ai/pwepcmonitor/releases) page. Each release includes:

- `pwe-pc-monitor-win-x64-<version>-setup.exe`, the installer (from 0.9.0);
- `pwe-pc-monitor-win-x64-<version>.zip`, the same self-contained build without an installer;
- a `.sha256` file for each, the SHA-256 checksum.

The `Actions` artifact is kept as a short-lived CI diagnostic (7 days). Releases are the stable public download path.

## Run a packaged build

To install:

1. Download `…-setup.exe` from the public Releases page.
2. Run it and approve the Windows prompt. The app appears in the Start menu as **PWE PC MONITOR**.
3. Look for the PWE wing in the Windows notification area. Windows may place a new icon in the overflow menu until it is pinned.

To upgrade, run the newer setup file. It asks the running copy to quit and keeps your settings.
To uninstall, use **Windows Settings → Apps**. This also removes **Launch at Login**. Your settings and logs stay in `%LOCALAPPDATA%\PWE\PC Monitor`; delete that folder if you do not want them.

To run without installing:

1. Download the Release zip.
2. Extract it to a normal user-writable folder.
3. Run `PwePcMonitor.exe`.

Only one copy runs at a time in a Windows session. Starting the app again opens the dashboard of the copy that already runs.

Both downloads are self-contained and do not require a separate .NET installation.

A copy from the zip has no uninstaller. To remove it, turn **Launch at Login** off in its menu, quit the app, then delete its folder.

### If Windows stops the file

Releases are not code-signed yet, so Windows cannot name the publisher. See [Code signing policy](#code-signing-policy).

If you see **Windows protected your PC**:

1. Open PowerShell in the download folder and run `Get-FileHash .\pwe-pc-monitor-win-x64-<version>-setup.exe`.
2. Compare the result with the `.sha256` file from the same Release. Upper and lower case do not matter. If the two differ, delete the file.
3. Choose **More info**, then **Run anyway**.

If **Smart App Control** blocks the file, this PC cannot run the app until releases are signed. Windows 11 has no exception for a single app, and we do not ask you to switch that protection off.

If a machine has a hardware-specific sensor problem, start `PwePcMonitor.exe --safe-mode` once. Safe mode keeps the dashboard and Windows-native CPU, memory, disk, network, battery and process readings while skipping enhanced sensor-driver access. The app writes startup and sampling diagnostics to `%LOCALAPPDATA%\PWE\PC Monitor\logs\latest.log`, and keeps the log of the last run beside it as `previous.log`.

Motherboard temperature chips and CPU/GPU temperature channels may require the official [PawnIO Setup](https://github.com/namazso/PawnIO.Setup/releases) support used by LibreHardwareMonitor or an elevated process. Administrator mode and PawnIO are separate prerequisites. The administrator access ends when the app quits: a copy that **Launch at Login** started has none, so choose **Restart with access** again after each sign-in. When PawnIO is missing, choose **Get PawnIO** in the dashboard, Settings menu or tray menu; the app opens the official installer download in your browser. After completing the UAC install, choose **Recheck sensors** so the current monitor session reopens its hardware connection. PWE does not bundle, download silently or execute a kernel driver installer. Some laptops and proprietary controllers do not expose readable or controllable channels at all.

Without PawnIO, the monitor still keeps Windows-native CPU usage, memory, disk, network, battery and process data, and LibreHardwareMonitor can expose any CPU/GPU/storage channels that the installed hardware and driver make available. Board EC/SMBus channels and most fan RPM channels remain unavailable by design. Windows' generic WMI temperature-probe class is not used as a CPU/GPU substitute because Microsoft documents that its `CurrentReading` is not populated by current implementations.

### GPU provider matrix

PWE does not bundle vendor driver DLLs or load an untrusted replacement. The packaged app asks LibreHardwareMonitor to use the vendor backend already installed with Windows graphics drivers and falls back to its generic GPU sensor channel when a vendor API is unavailable.

| GPU family | Driver backend | Runtime boundary |
| --- | --- | --- |
| NVIDIA GeForce / RTX / Quadro | [NVAPI thermal API](https://docs.nvidia.com/nvapi/group__gputhermal.html) | NVIDIA's `nvapi64.dll` supplied by the display driver |
| AMD Radeon | [AMD ADL/ADL2](https://gpuopen.com/archived/adl/) backend (ADLX is the newer SDK) | AMD's `atiadlxx.dll` supplied by the display driver |
| Intel UHD / Iris / Arc | [Intel Graphics Control Library (IGCL)](https://intel.github.io/drivers.gpu.control-library/Control/api.html) | Intel's `ControlLib.dll` supplied by the graphics driver |

The UI reports the selected source as `NVIDIA NVAPI via LibreHardwareMonitor`, `AMD ADL via LibreHardwareMonitor` or `Intel IGCL via LibreHardwareMonitor` in Sensor diagnostics. If the driver does not expose a readable temperature, the temperature field is hidden and the reason remains available in Settings; no estimate is shown. These GPU driver telemetry paths do not require PawnIO. PawnIO remains an optional path for protected motherboard/controller channels.

## Build from source

Install the .NET 10 SDK, then run:

```powershell
dotnet restore PwePcMonitor.slnx
dotnet build PwePcMonitor.slnx --configuration Release
./scripts/build-windows.ps1 -Runtime win-x64 -PackageVersion dev
```

The publish output is written to `artifacts/win-x64`; the zip and checksum are written to `artifacts/`.

To build the installer, install [Inno Setup](https://jrsoftware.org/isinfo.php) 6.5 or later, then run:

```powershell
./scripts/build-installer.ps1
./scripts/test-installer.ps1
```

The second script installs, starts, upgrades and uninstalls a separate test copy. It does not touch an installed PWE PC MONITOR.

The app carries its own .NET runtime, so a .NET security update reaches people only through a new release. Microsoft publishes them on the second Tuesday of a month. If one of its fixes touches the desktop runtime, build and publish a patch release.

## Architecture

```text
src/Pwe.PcMonitor/
  Models/                 snapshots, readings and health rules
  Services/
    WindowsMetricsReader  basic CPU, memory, disk, network, battery and process data
    SystemSampler         read-only LibreHardwareMonitor adapter, vendor-aware GPU temperature selection and graceful fallback
    MemoryOptimizer        opt-in user-session working-set trim; no process termination or standby-list purge
    GpuTemperatureProvider maps NVIDIA NVAPI, AMD ADL and Intel IGCL-backed GPU sensors
    SensorAccessService    explicit official PawnIO link, elevation and recheck flow
    ThemeManager          brand palette and system theme selection
    StartupService        current-user launch-at-login entry
    AppInstance           one copy per session; show and quit signals
  ViewModels/             sampling loop, history and formatted UI state
  Controls/               lightweight sparkline renderer
  App.*                   tray lifecycle and dynamic icon
  MainWindow.*            dashboard and settings surface
installer/PwePcMonitor.iss  Inno Setup installer
```

The application runs as the signed-in user (`asInvoker`). It does not contain a privileged helper, does not write fan controls, and does not transmit telemetry.

## Health colours

- **Calm:** normal text colour. No attention colour is spent on a normal reading.
- **Warm:** PWE amber.
- **Hot:** coral, reserved for a genuine warning.

The badge and the notification-area icon speak of temperature only: the hotter of CPU and GPU decides, and the badge names it. A full drive or busy memory colours its own card.

CPU/GPU temperature defaults are warm at 75 °C and hot at 92 °C. These are presentation thresholds only; they do not change hardware behaviour. **All Sensors** lists drive temperatures without a colour.

## Verification boundary

The solution can be compiled from macOS with Windows targeting enabled. Run `dotnet run --project tests/Pwe.Regression -c Release` for counter, temperature and missing-value checks. On Windows, also run `dotnet run --project tests/Pwe.WindowsRegression -c Release` for view-model and hidden-popup checks.

GitHub Actions builds and packages Windows x64, runs both suites, and launches the published EXE in safe/enhanced sampler smoke modes. Success requires initialization, valid CPU/memory sampling, resource disposal and exit code zero; a 60-second timeout fails the check. Smoke mode does not show a desktop window. Mixed-DPI interaction, visual accessibility, foreground memory protection, sleep/resume and physical GPU/driver combinations still require real-PC validation. See [the v0.8.0 execution report](docs/release-v0.8.0.md).

The [monitoring follow-up audit](docs/review-v0.7.2-optimization-plan.md#8-2026-10-02-监控链路补充核实) distinguishes verified sampling/semantic gaps from performance hypotheses. The 0.8.1 interface update does not silently change those telemetry policies.

## Support

PWE PC MONITOR is free and will stay that way: nothing is locked, and the app never asks. If it has
earned a place on your desktop, [pwestudio.site/support](https://pwestudio.site/support) says how to
give something back — one page for every free PWE tool. The most useful thing is often a report from
hardware we do not have: open an issue and paste what **Settings → Sensor diagnostics → Copy diagnostics** gives you. It lists the hardware and its channels, and holds no PC name, user name, address or serial number. The same
links are at the bottom of the Settings menu.

## Code signing policy

Releases are not code-signed yet. We are applying to the SignPath Foundation. If it accepts the project, releases will carry this line: "Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org)".

- Committer, reviewer and approver: [kenshinice-ai](https://github.com/kenshinice-ai).
- GitHub Actions builds every release from this repository, and a person approves each one.

## Privacy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. It opens a web page only when you choose a link in its menu.

## Licences and brand

Source code is MIT licensed. LibreHardwareMonitor is MPL-2.0. Bundled fonts use the SIL Open Font License 1.1. The other bundled libraries and their licences are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

PWE names, the PWE wing mark and related brand assets are not granted under the MIT source-code licence. See [LICENSE](LICENSE).
