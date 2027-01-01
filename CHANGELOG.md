# Changes

## 0.2.0

- Download one portable EXE with the CPU sensor libraries, signed HAWK driver and open-source notices embedded.
- Choose built-in CPU readings on first launch or continue with basic monitoring. A standard-user dashboard uses a separate, permission-gated CPU reader.
- View package or die temperature, the hottest core, individual core temperatures, average core clock and package power where supported. No external CPU utility is required.
- Choose which CPU reading appears in charts and widgets. Warnings consider the warmest available CPU reading.
- Save package and core temperatures separately in CSV files. Compare plans with the selected temperature source and flag changes between eligible samples. Older sessions remain readable.
- Retain optional Core Temp and LibreHardwareMonitor compatibility. Use `--basic` for a launch without the built-in reader.

## 0.1.0

First public Windows preview.

- Configurable tray icons, a floating strip, pinnable detail panels, and light and dark dashboards.
- CPU, GPU, memory, disks, network, battery, sensors, Bluetooth and world clocks.
- Local alerts, CSV recording, historical graphs and side-by-side power plan comparisons.
- Optional firmware controls for the validated Legion 5 Pro configuration, with guarded transitions and recovery checks.
- Source build, synthetic sensor and cooling checks, UI rendering and a live read-only smoke test.
