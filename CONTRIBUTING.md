# Contributing

TrayScope targets Windows x64 and the .NET Framework 4.8 desktop stack. The reference build uses C# 5 syntax so a Windows machine with the framework compiler can build it without downloading packages. The SDK-style project is an optional editing entry point.

## Local workflow

Run the commands from the repository root on Windows.

```powershell
.\build.cmd -Test -Render
.\out\Checks.exe --live
.\out\TrayScope.exe
```

The default tests use fake cooling hardware and in-memory sensor data. Rendering uses sample data and writes only to `out\previews`. The optional live test briefly shows notification icons, reads real metrics, opens an invisible dashboard, exercises navigation, and deletes its own temporary logs. It never issues a firmware command. Run live tests in a Windows desktop session. No elevated access is required for ordinary checks.

For a release, run `tools\Package.ps1` in a clean checkout. It builds and tests the app and writes a four-file ZIP and its SHA-256 digest under `artifacts`. It refuses to overwrite an existing archive.

Use CSharpier 1.3.0 with the included configuration to format C# if available. The formatter is optional and separate from the build. To regenerate the original icon, run `tools\MakeIcon.ps1`.

## Project map

- **Program.cs** hosts the WPF dispatcher, one background sampler, the global shortcut and single-instance activation. Only the dispatcher updates controls. Hardware mode changes are serialized with reads.
- **Model.cs**, **State.cs** and **Preferences.cs** separate the latest snapshot, the chart buffer, live view state and local settings. A missing measurement uses `double.NaN` or an explicit unavailable flag.
- **Sampling/** contains Windows, PDH, Bluetooth, Core Temp, LibreHardwareMonitor, NVML and power interfaces. Keep optional providers independent. No external network calls belong in a sampler.
- **UI/** holds widgets, graph drawing, flyouts, strip, dashboard and tray icons. Use the existing design palette and inspect both themes, narrow sizes and missing-sensor states.
- **Sessions.cs** encodes the local CSV schema. Preserve existing column order, append new fields, and test a round trip with a non-English decimal separator.
- **tests/Checks.cs** contains tests, synthetic UI fixtures and the live smoke check. **tests/Probe.cs** is a developer diagnostic that reads only aggregate metrics.

## Hardware changes

Keep read-only monitoring useful without UAC. The Lenovo write path has a narrow model and firmware allow-list. Changes to it need hardware-specific evidence, clear recovery steps and tests for rejected commands, missing data, unplugged operation and rollback. Do not broaden the allow-list solely because a different model reports a similarly named interface.

## Pull requests

Explain the behavior, include relevant tests and identify the Windows version or device family needed to reproduce it. Screenshots should use test data. Avoid uploading personal session logs, full hardware dumps, device addresses, serial numbers or local paths. Report security concerns using [SECURITY.md](SECURITY.md).
