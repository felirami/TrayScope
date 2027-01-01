<p align="center">
  <img src="assets/mark.png" width="82" alt="">
</p>

<h1 align="center">TrayScope</h1>

<p align="center">A Windows system monitor that fits in your notification area.</p>

<p align="center">
  <a href="https://github.com/felirami/TrayScope/releases/latest"><strong>Download for Windows x64</strong></a>
  · <a href="docs/guide.md">User guide</a>
  · <a href="#build-from-source">Build from source</a>
  · <a href="LICENSE">MIT license</a>
</p>

![TrayScope floating strip and pinned CPU, sensor and network panels with example readings](docs/images/panels.png)

Click a tray widget to see a live graph. Pin a panel, drag it by the title, then open another alongside it. Use the floating strip for more space or hide it and keep just a number or a set of bars beside the Windows clock.

TrayScope is an independent C# and WPF project inspired by [Stats for macOS](https://github.com/exelban/stats). It reads local Windows data. There is no account, telemetry server, bundled driver or background service. Screenshots show synthetic examples rendered by the test suite.

## Get started

1. Download the portable **win-x64 ZIP** from [Releases](https://github.com/felirami/TrayScope/releases/latest). Extract it and open `TrayScope.exe`. The executable is unsigned. Check the published SHA-256 or build from source.
2. Open **Settings → Widgets**. Choose Everyday, Gaming or Minimal, then pick which modules appear in the tray and strip. Look under the Windows overflow arrow if a tray icon is hidden.
3. Click a widget for details or right-click a tray icon for quick actions. Closing the dashboard keeps monitoring active. Choose **Exit TrayScope** to quit.

Use Windows 10 or 11 x64 with .NET Framework 4.8 or later. Start as a normal user. Most readings come directly from Windows. Availability varies by driver, permissions and hardware. A dash means there is no reading.

## What you can see

| Module | Readings |
| --- | --- |
| CPU | Utilization, logical processor bars, frequency, hottest reported core, top processes |
| GPU | NVIDIA load, temperature, VRAM, clock and power where supported, with Windows engine load as a fallback |
| Memory | Physical use, cache, committed memory and largest working sets |
| Storage | Fixed volume capacity and physical read/write rates |
| Network | Inbound and outbound rates, totals since launch and active adapters |
| Battery | Charge, source, estimated time, capacity, health and cycles where exposed |
| Sensors | Temperature history, per-core readings, warnings and optional Legion cooling |
| Bluetooth | Opt-in local device inventory with last reported battery values |
| Clock | Calendar, local time and up to six additional Windows time zones |
| Sessions | Local CSV logs, temperature peaks, load filters and cooling comparisons |

![TrayScope overview showing CPU, GPU, memory, cooling, storage and activity graphs](docs/images/overview.png)

Choose light, dark or system appearance. Set the sampling interval to 1, 2, 5 or 10 seconds. Customize individual widgets with a color and a number, line, bars, ring or dot. The dashboard keeps up to an hour in memory. CSV logging is opt-in.

### Temperature and gaming

CPU temperature requires a compatible running provider, either [Core Temp](https://www.alcpu.com/CoreTemp/) or [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor). Install and run it separately under its own license. Leave Core Temp in absolute temperature mode. A supported NVIDIA driver can provide GPU readings on its own.

**Fan control is device-specific.** The optional Lenovo integration checks for Legion 5 Pro 16ACH6H, machine type `82JQ`, BIOS `GKCN65WW`, and elevation. Other models can use the monitoring features. TrayScope never changes cooling on launch. On supported hardware, maximum fans use Lenovo Custom mode. The Windows power plan is a separate choice. Exiting leaves the last setting in place. See the [cooling and session guide](docs/guide.md#compare-two-power-plans) before changing modes.

<p align="center">
  <img src="docs/images/gaming.png" alt="Gaming strip showing processor and graphics temperatures, memory usage and minimum fan RPM">
</p>

## Build from source

The Windows build uses the in-box .NET Framework C# compiler. No package restore or downloaded SDK is needed for this path.

```powershell
git clone https://github.com/felirami/TrayScope.git
Set-Location TrayScope
.\build.cmd -Test
.\out\TrayScope.exe
```

Use `build.cmd -Test -Render` to generate the UI gallery under `out\previews`. Use `out\Checks.exe --live` for a short, read-only Windows integration check. The optional SDK-style project is for Visual Studio users with the .NET desktop workload and .NET Framework 4.8 targeting pack.

## Contribute

See [CONTRIBUTING.md](CONTRIBUTING.md) for the sampler architecture, test commands and hardware support policy. [SECURITY.md](SECURITY.md) explains the privilege boundary and reporting process. Source and original artwork are available under the [MIT license](LICENSE).
