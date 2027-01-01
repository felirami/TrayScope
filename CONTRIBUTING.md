# Contributing

TrayScope targets Windows x64 and the .NET Framework 4.8 desktop stack. The reference build uses the Windows framework compiler and C# 5 syntax. The first build restores the packages pinned in `sensors.lock.json` from NuGet and checks the archive and assembly SHA-256 digests. Supply an offline folder with `build.cmd -Test -PackageSource C:\packages` using lowercase NuGet flat-container filenames. The SDK-style project is an optional editing entry point.

## Local workflow

Run the commands from the repository root on Windows.

```powershell
.\build.cmd -Test -Render
.\out\Checks.exe --live
.\out\TrayScope.exe
```

The default tests use fake cooling hardware and in-memory sensor data. Rendering uses sample data and writes only to `out\previews`. The optional live test briefly shows notification icons, reads real metrics, opens an invisible dashboard, exercises navigation, and deletes its own temporary logs. It never issues a firmware command. Run live tests in a Windows desktop session. No elevated access is required for ordinary checks.

Optional hardware tests require supported hardware and Windows permission to start the CPU reader. `out\Checks.exe --native` takes six direct samples with no external monitoring providers. `out\Checks.exe --live-native` tests the real dashboard, sampler, source selection and log. Run from a standard desktop to exercise the separate elevated reader. An already elevated session uses the sensor directly. Neither test requests fan changes.

For a release, run `tools\Package.ps1` in a clean checkout. It verifies the embedded HAWK binary hash and Windows signature, runs the tests, and checks all ten libraries in the built executable. It writes a standalone EXE, a five-file ZIP and both SHA-256 files in `artifacts`. It refuses to overwrite an existing archive. Update the signed driver validation, package lock and third-party notices together when upgrading dependencies.

Use CSharpier 1.3.0 with the included configuration to format C# if available. The formatter is optional and separate from the build. To regenerate the original icon, run `tools\MakeIcon.ps1`.

## Project map

- **Program.cs** hosts the WPF dispatcher, one background sampler, the global shortcut and single-instance activation. Only the dispatcher updates controls. Hardware mode changes are serialized with reads.
- **Model.cs**, **State.cs** and **Preferences.cs** separate the latest snapshot, the chart buffer, live view state and local settings. A missing measurement uses `double.NaN` or an explicit unavailable flag.
- **Sampling/** contains Windows, PDH, Bluetooth, built-in CPU, Core Temp, LibreHardwareMonitor, NVML and power interfaces. **BuiltInCpu.cs** maps stable CPU sensor IDs and uses the high-level BlackSharp provider. **CpuBridge.cs** isolates the elevated sensor process and transfers bounded numeric readings. Keep optional providers independent. No external network calls belong in a sampler.
- **UI/** holds widgets, graph drawing, flyouts, strip, dashboard and tray icons. Use the existing design palette and inspect both themes, narrow sizes and missing-sensor states.
- **Sessions.cs** encodes the local CSV schema. Preserve existing column order, append new fields, and test a round trip with a non-English decimal separator.
- **tests/Checks.cs** contains tests, synthetic UI fixtures and the live smoke check. **tests/Probe.cs** is a developer diagnostic that reads only aggregate metrics.

## Hardware changes

Keep read-only monitoring useful without UAC. The Lenovo write path has a narrow model and firmware allow-list. Changes to it need hardware-specific evidence, clear recovery steps and tests for rejected commands, missing data, unplugged operation and rollback. Do not broaden the allow-list solely because a different model reports a similarly named interface.

## Pull requests

Explain the behavior, include relevant tests and identify the Windows version or device family needed to reproduce it. Screenshots should use test data. Avoid uploading personal session logs, full hardware dumps, device addresses, serial numbers or local paths. Report security concerns using [SECURITY.md](SECURITY.md).
