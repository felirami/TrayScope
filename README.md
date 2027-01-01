<p align="center">
  <img src="assets/mark.png" width="82" alt="">
</p>

<h1 align="center">TrayScope</h1>

<p align="center">A Windows system monitor that fits in your notification area.</p>

<p align="center">
  <a href="https://github.com/felirami/TrayScope/releases/latest/download/TrayScope.exe"><strong>Download TrayScope.exe for Windows x64</strong></a>
  · <a href="docs/guide.md">User guide</a>
  · <a href="#build-from-source">Build from source</a>
  · <a href="LICENSE">MIT license</a>
</p>

![TrayScope floating strip and pinned CPU, sensor and network panels with example readings](docs/images/panels.png)

Click a tray widget to see a live graph. Pin a panel, drag it by the title, then open another alongside it. Use the floating strip for more space or hide it and keep just a number or a set of bars beside the Windows clock.

TrayScope is an independent C# and WPF project inspired by [Stats for macOS](https://github.com/exelban/stats). Measurements stay on your PC. The optional CPU reader is built into the executable. Screenshots use synthetic readings from the test suite.

## Get started

1. [Download TrayScope.exe](https://github.com/felirami/TrayScope/releases/latest/download/TrayScope.exe) and open it from its own folder. The EXE is unsigned. [Releases](https://github.com/felirami/TrayScope/releases/latest) includes SHA-256 checksums and an optional ZIP with the guide and license files.
2. Choose **Enable CPU readings** and approve the Windows prompt for the CPU reader. On supported processors, open **Sensors** to see package temperature, hottest core and individual readings. No installer, separate monitoring app or runtime download is needed.
3. Prefer to skip administrator access? Choose **Use basic monitoring**. You can change this later under **Sensors → Set up**.
4. Open **Settings → Widgets** to pick Everyday, Gaming or Minimal. Click a widget for details or right-click for quick actions. Look under the Windows overflow arrow for hidden icons. Closing the dashboard leaves monitoring active. Choose **Exit TrayScope** to quit.

Use Windows 10 or 11 x64 with .NET Framework 4.8 or later. Start as a normal user. A dash means a reading is unavailable. When upgrading, choose **Exit TrayScope** in the old version first. Settings and recordings stay in your local app data folder.

## What you can see

| Module | Readings |
| --- | --- |
| CPU | Utilization, logical processor bars, frequency, package power, package and core temperatures, top processes |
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

The built-in reader uses [BlackSharp.Hardware.CPU](https://github.com/Blacktempel/BlackSharp.Hardware/tree/4dc9afe7823f7acb01e69c1c28eff96f3a6bfde3/BlackSharp.Hardware.CPU) and the Microsoft-signed [HAWK driver](https://github.com/Blacktempel/BlackSharp.Driver). Windows may ask for permission each launch. The reader runs separately from a standard-user dashboard and releases its driver session on exit. See the [security notes](SECURITY.md) for details. Support depends on your CPU, firmware and Windows policy. Hardware testing included a Ryzen 7 5800H. Keep Windows security protections enabled.

**Package / die** is the default CPU reading. Switch to **Hottest core** in **Settings → General**. Warnings use the warmer value. Sessions save both when available and flag a change of sensor during a plan comparison. If built-in readings are unavailable, TrayScope can use Core Temp or LibreHardwareMonitor if already running. A supported NVIDIA driver can supply GPU temperatures independently.

![Sensors dashboard showing the built-in CPU reader, core temperatures and optional cooling controls](docs/images/sensors.png)

**Fan control is device-specific.** The optional Lenovo integration checks for Legion 5 Pro 16ACH6H, machine type `82JQ`, BIOS `GKCN65WW`, and elevation. Other models can use the monitoring features. TrayScope never changes cooling on launch. On supported hardware, maximum fans use Lenovo Custom mode. The Windows power plan is a separate choice. Exiting leaves the last setting in place. See the [cooling and session guide](docs/guide.md#compare-two-power-plans) before changing modes.

<p align="center">
  <img src="docs/images/gaming.png" alt="Gaming strip showing processor and graphics temperatures, memory usage and minimum fan RPM">
</p>

## Build from source

The reference build uses the Windows .NET Framework C# compiler. The first build downloads the pinned NuGet packages in [sensors.lock.json](sensors.lock.json), verifies the package and library hashes and embeds the libraries. Subsequent builds reuse the local cache. For an offline build, pass `-PackageSource` with a directory of the pinned NuGet packages.

```powershell
git clone https://github.com/felirami/TrayScope.git
Set-Location TrayScope
.\build.cmd -Test
.\out\TrayScope.exe
```

Use `build.cmd -Test -Render` to generate the UI gallery under `out\previews`. Use `out\Checks.exe --live` for a basic Windows integration check. On supported hardware, `out\Checks.exe --live-native` also exercises the CPU reader and can prompt for Windows administrator permission. The optional SDK-style project is for Visual Studio users with the .NET desktop workload and .NET Framework 4.8 targeting pack.

## Contribute

See [CONTRIBUTING.md](CONTRIBUTING.md) for the sampler architecture, test commands and hardware support policy. [SECURITY.md](SECURITY.md) explains the privilege boundary and reporting process. The original source and artwork use the [MIT license](LICENSE). See [third-party notices](THIRD-PARTY-NOTICES.txt) for bundled components, including MPL-2.0 sources.
